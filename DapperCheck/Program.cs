using DapperCheck.Data;
using DapperCheck.Models;
using DapperCheck.Repositories;
using DapperCheck.Services;
using DapperCheck.UnitOfWork;
using Microsoft.Extensions.Configuration;

// ── Configuration ─────────────────────────────────────────────────────────────
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

var connectionString = config.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Connection string 'Postgres' not found.");

// ── Bootstrap schema ──────────────────────────────────────────────────────────
Console.WriteLine("⚙️  Ensuring database schema...");
await DbInitializer.EnsureCreatedAsync(connectionString);

// ═════════════════════════════════════════════════════════════════════════════
//  PATTERN A — Standalone (separate connection per call)
//  Use this for simple, independent reads/writes that don't need atomicity.
// ═════════════════════════════════════════════════════════════════════════════
Console.WriteLine("\n══════════════════════════════════════════════");
Console.WriteLine("  PATTERN A: Standalone (separate connections)");
Console.WriteLine("══════════════════════════════════════════════");

var productRepo = new ProductRepository(connectionString);

// Each method opens + closes its own pooled connection — perfectly fine for
// independent operations.
var laptop = await productRepo.InsertAsync(new Product
{
    Name = "Laptop Pro", Category = "Electronics", Price = 1299.99m, StockQuantity = 10
});
Console.WriteLine($"✅  Inserted  → {laptop.Id}: {laptop.Name}");

laptop.Price = 1199.99m;
await productRepo.UpdateAsync(laptop);
Console.WriteLine($"✅  Updated   → price now 1199.99");

// SELECT
var all = await productRepo.GetAllAsync();
Console.WriteLine($"✅  SELECT    → {all.Count()} product(s) in DB");

// ═════════════════════════════════════════════════════════════════════════════
//  PATTERN B — Unit of Work (ONE connection, ONE transaction)
//  Use this when multiple CRUDs in one business request must all succeed
//  or all fail together (atomicity).
// ═════════════════════════════════════════════════════════════════════════════
Console.WriteLine("\n══════════════════════════════════════════════");
Console.WriteLine("  PATTERN B: Unit of Work (single connection + transaction)");
Console.WriteLine("══════════════════════════════════════════════");

// 'await using' guarantees automatic ROLLBACK if CommitAsync is never reached.
await using (var uow = await UnitOfWork.CreateAsync(connectionString))
{
    try
    {
        // ── Step 1: INSERT a new product ───────────────────────────────────
        var keyboard = await uow.Products.InsertAsync(
            new Product { Name = "Mech Keyboard", Category = "Accessories", Price = 149.99m, StockQuantity = 50 },
            uow.Connection, uow.Transaction);
        Console.WriteLine($"  1️⃣  INSERT product  → Id={keyboard.Id}  Name={keyboard.Name}");

        // ── Step 2: INSERT an order for that product ───────────────────────
        var order = await uow.OrderItems.InsertAsync(
            new OrderItem { ProductId = keyboard.Id, ProductName = keyboard.Name, Quantity = 3, UnitPrice = keyboard.Price },
            uow.Connection, uow.Transaction);
        Console.WriteLine($"  2️⃣  INSERT order    → Id={order.Id}  Total={order.TotalPrice:C}");

        // ── Step 3: UPDATE stock ───────────────────────────────────────────
        keyboard.StockQuantity -= order.Quantity;
        await uow.Products.UpdateAsync(keyboard, uow.Connection, uow.Transaction);
        Console.WriteLine($"  3️⃣  UPDATE stock    → now {keyboard.StockQuantity} units");

        // ── Step 4: DELETE the laptop inserted in Pattern A ────────────────
        var deleted = await uow.Products.DeleteAsync(laptop.Id, uow.Connection, uow.Transaction);
        Console.WriteLine($"  4️⃣  DELETE product  → {deleted} row(s) removed (Id={laptop.Id})");

        // ── All steps succeeded → commit the entire batch ──────────────────
        await uow.CommitAsync();
        Console.WriteLine("\n✅  Transaction COMMITTED — all 4 operations are durable.");
    }
    catch (Exception ex)
    {
        // UoW auto-rolls back via DisposeAsync, but we can call it explicitly too.
        await uow.RollbackAsync();
        Console.WriteLine($"\n❌  Transaction ROLLED BACK — {ex.Message}");
    }
}

// ═════════════════════════════════════════════════════════════════════════════
//  PATTERN C — Simulated FAILURE (rollback demo)
//  Shows that a mid-transaction error leaves DB unchanged.
// ═════════════════════════════════════════════════════════════════════════════
Console.WriteLine("\n══════════════════════════════════════════════");
Console.WriteLine("  PATTERN C: Simulated failure → auto rollback");
Console.WriteLine("══════════════════════════════════════════════");

var countBefore = (await productRepo.GetAllAsync()).Count();
Console.WriteLine($"  Products before failed tx: {countBefore}");

await using (var uow = await UnitOfWork.CreateAsync(connectionString))
{
    // INSERT something ...
    var monitor = await uow.Products.InsertAsync(
        new Product { Name = "Monitor 4K", Category = "Electronics", Price = 599.99m, StockQuantity = 5 },
        uow.Connection, uow.Transaction);
    Console.WriteLine($"  ➕ Inserted (not yet committed) Id={monitor.Id}");

    // ... then something goes wrong — CommitAsync is NEVER called.
    Console.WriteLine("  💥 Simulating error — skipping CommitAsync");
} // ← DisposeAsync fires here → automatic ROLLBACK

var countAfter = (await productRepo.GetAllAsync()).Count();
Console.WriteLine($"  Products after failed tx : {countAfter}  (same as before ✅)");

// ── Final state ───────────────────────────────────────────────────────────────
Console.WriteLine("\n📋  Final product list:");
PrintProducts(await productRepo.GetAllAsync());

// ═════════════════════════════════════════════════════════════════════════════
//  BENCHMARK — per-step timing: separate connection vs single UoW connection
// ═════════════════════════════════════════════════════════════════════════════
Console.WriteLine("\n══════════════════════════════════════════════");
Console.WriteLine("  BENCHMARK: Separate conn vs Single UoW conn");
Console.WriteLine("══════════════════════════════════════════════");

var benchmark = new BenchmarkService(connectionString, iterations: 5);
await benchmark.RunAsync();


// ── Helper ────────────────────────────────────────────────────────────────────
static void PrintProducts(IEnumerable<Product> products)
{
    var list = products.ToList();
    if (list.Count == 0) { Console.WriteLine("   (empty)"); return; }
    Console.WriteLine($"   {"ID",-5} {"Name",-25} {"Category",-15} {"Price",10} {"Stock",8}");
    Console.WriteLine("   " + new string('─', 65));
    foreach (var p in list)
        Console.WriteLine($"   {p.Id,-5} {p.Name,-25} {p.Category,-15} {p.Price,10:C} {p.StockQuantity,8}");
}
