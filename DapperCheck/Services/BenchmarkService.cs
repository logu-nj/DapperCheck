using System.Diagnostics;
using DapperCheck.Models;
using DapperCheck.Repositories;
using DapperCheck.UnitOfWork;
using Npgsql;

namespace DapperCheck.Services;

/// <summary>
/// Runs the same 4-step business operation (INSERT product, INSERT order,
/// UPDATE stock, DELETE product) in two modes and reports per-step timing.
///
/// Mode A – Separate connection : each method opens its own pooled connection.
/// Mode B – Single UoW           : one connection + one transaction shared by all.
/// </summary>
public sealed class BenchmarkService
{
    private readonly string _connectionString;
    private readonly int    _iterations;

    public BenchmarkService(string connectionString, int iterations = 5)
    {
        _connectionString = connectionString;
        _iterations       = iterations;
    }

    // ─────────────────────────────────────────────────────────────────────────
    public async Task RunAsync()
    {
        Console.WriteLine();
        Console.WriteLine("┌─────────────────────────────────────────────────────────────────┐");
        Console.WriteLine("│          CONNECTION BENCHMARK  (all times in ms)                 │");
        Console.WriteLine($"│          Iterations per mode: {_iterations,-35}│");
        Console.WriteLine("└─────────────────────────────────────────────────────────────────┘");

        // Warm the pool so the first call doesn't pay cold-start penalty
        await WarmUpPoolAsync();

        var separateResults = new List<StepResult[]>();
        var uowResults      = new List<StepResult[]>();

        for (int i = 0; i < _iterations; i++)
        {
            separateResults.Add(await RunSeparateConnectionsAsync(i + 1));
            uowResults.Add(await RunUnitOfWorkAsync(i + 1));
        }

        PrintIterationTable(separateResults, "MODE A — Separate connection per call");
        PrintIterationTable(uowResults,      "MODE B — Single UoW connection + transaction");
        PrintSummaryTable(separateResults, uowResults);
    }

    // ── MODE A: each repository call opens its own connection ─────────────────
    private async Task<StepResult[]> RunSeparateConnectionsAsync(int iteration)
    {
        var repo    = new ProductRepository(_connectionString);
        var oRepo   = new OrderItemRepository(_connectionString);
        var steps   = new StepResult[4];
        var sw      = new Stopwatch();

        // 1 – INSERT product
        sw.Restart();
        var product = await repo.InsertAsync(new Product
        {
            Name = $"Bench-Sep-{iteration}", Category = "Test",
            Price = 99.99m, StockQuantity = 100
        });
        steps[0] = new("INSERT product", sw.Elapsed.TotalMilliseconds);

        // 2 – INSERT order  (new connection)
        sw.Restart();
        var order = await oRepo.InsertAsync(new OrderItem
        {
            ProductId = product.Id, ProductName = product.Name,
            Quantity = 2, UnitPrice = product.Price
        });
        steps[1] = new("INSERT order", sw.Elapsed.TotalMilliseconds);

        // 3 – UPDATE stock  (new connection)
        sw.Restart();
        product.StockQuantity -= order.Quantity;
        await repo.UpdateAsync(product);
        steps[2] = new("UPDATE stock", sw.Elapsed.TotalMilliseconds);

        // 4 – DELETE product  (new connection)
        sw.Restart();
        // delete order first (FK constraint)
        await oRepo.DeleteAsync(order.Id);
        await repo.DeleteAsync(product.Id);
        steps[3] = new("DELETE product", sw.Elapsed.TotalMilliseconds);

        return steps;
    }

    // ── MODE B: one connection + one transaction for all 4 steps ─────────────
    private async Task<StepResult[]> RunUnitOfWorkAsync(int iteration)
    {
        var steps = new StepResult[4];
        var sw    = new Stopwatch();

        await using var uow = await DapperCheck.UnitOfWork.UnitOfWork.CreateAsync(_connectionString);

        // 1 – INSERT product
        sw.Restart();
        var product = await uow.Products.InsertAsync(new Product
        {
            Name = $"Bench-UoW-{iteration}", Category = "Test",
            Price = 99.99m, StockQuantity = 100
        }, uow.Connection, uow.Transaction);
        steps[0] = new("INSERT product", sw.Elapsed.TotalMilliseconds);

        // 2 – INSERT order
        sw.Restart();
        var order = await uow.OrderItems.InsertAsync(new OrderItem
        {
            ProductId = product.Id, ProductName = product.Name,
            Quantity = 2, UnitPrice = product.Price
        }, uow.Connection, uow.Transaction);
        steps[1] = new("INSERT order", sw.Elapsed.TotalMilliseconds);

        // 3 – UPDATE stock
        sw.Restart();
        product.StockQuantity -= order.Quantity;
        await uow.Products.UpdateAsync(product, uow.Connection, uow.Transaction);
        steps[2] = new("UPDATE stock", sw.Elapsed.TotalMilliseconds);

        // 4 – DELETE (cleanup inside the same transaction)
        sw.Restart();
        await uow.OrderItems.DeleteAsync(order.Id,  uow.Connection, uow.Transaction);
        await uow.Products.DeleteAsync(product.Id,  uow.Connection, uow.Transaction);
        steps[3] = new("DELETE product", sw.Elapsed.TotalMilliseconds);

        await uow.CommitAsync();
        return steps;
    }

    // ── Warm up: open + close one connection so Npgsql pool is ready ─────────
    private async Task WarmUpPoolAsync()
    {
        Console.WriteLine("  🔥 Warming connection pool...");
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        Console.WriteLine("  ✅ Pool ready.\n");
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Printing helpers
    // ─────────────────────────────────────────────────────────────────────────

    private static void PrintIterationTable(List<StepResult[]> runs, string title)
    {
        Console.WriteLine();
        Console.WriteLine($"  ┌── {title}");

        // Header
        Console.Write($"  │  {"Step",-16}");
        for (int i = 0; i < runs.Count; i++)
            Console.Write($"  Run{i + 1,2}(ms)");
        Console.WriteLine($"  {"Avg(ms)",9}");
        Console.WriteLine("  │  " + new string('─', 16 + runs.Count * 11 + 12));

        int stepCount = runs[0].Length;
        for (int s = 0; s < stepCount; s++)
        {
            var label = runs[0][s].Label;
            Console.Write($"  │  {label,-16}");
            double sum = 0;
            foreach (var run in runs)
            {
                Console.Write($"  {run[s].Ms,9:F2}");
                sum += run[s].Ms;
            }
            Console.WriteLine($"  {sum / runs.Count,9:F2}");
        }

        // Totals row
        Console.WriteLine("  │  " + new string('─', 16 + runs.Count * 11 + 12));
        Console.Write($"  │  {"TOTAL",-16}");
        double grandTotal = 0;
        foreach (var run in runs)
        {
            double t = run.Sum(r => r.Ms);
            Console.Write($"  {t,9:F2}");
            grandTotal += t;
        }
        Console.WriteLine($"  {grandTotal / runs.Count,9:F2}");
    }

    private static void PrintSummaryTable(
        List<StepResult[]> sepRuns,
        List<StepResult[]> uowRuns)
    {
        Console.WriteLine();
        Console.WriteLine("  ┌── SUMMARY — Average per step (ms)");
        Console.WriteLine($"  │  {"Step",-16}  {"SeparateConn",12}  {"UoW (Single)",12}  {"Δ Diff",10}  {"Faster",8}");
        Console.WriteLine("  │  " + new string('─', 72));

        int stepCount = sepRuns[0].Length;
        double totalSep = 0, totalUow = 0;

        for (int s = 0; s < stepCount; s++)
        {
            double avgSep = sepRuns.Average(r => r[s].Ms);
            double avgUow = uowRuns.Average(r => r[s].Ms);
            double diff   = avgSep - avgUow;
            string faster = diff > 0 ? "UoW ✅" : diff < 0 ? "Separate" : "Tie";
            Console.WriteLine(
                $"  │  {sepRuns[0][s].Label,-16}  {avgSep,12:F2}  {avgUow,12:F2}  {diff,10:F2}  {faster,8}");
            totalSep += avgSep;
            totalUow += avgUow;
        }

        Console.WriteLine("  │  " + new string('─', 72));
        double totalDiff = totalSep - totalUow;
        string totalFaster = totalDiff > 0 ? "UoW ✅" : totalDiff < 0 ? "Separate" : "Tie";
        Console.WriteLine(
            $"  │  {"TOTAL",-16}  {totalSep,12:F2}  {totalUow,12:F2}  {totalDiff,10:F2}  {totalFaster,8}");
        Console.WriteLine();

        double pct = totalSep > 0 ? (totalDiff / totalSep) * 100 : 0;
        Console.WriteLine($"  💡 UoW is {Math.Abs(pct):F1}% {(totalDiff >= 0 ? "faster" : "slower")} than separate connections on average.");
        Console.WriteLine();
    }

    private record StepResult(string Label, double Ms);
}
