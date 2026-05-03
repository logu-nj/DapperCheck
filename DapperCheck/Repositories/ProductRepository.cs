using Dapper;
using DapperCheck.Models;
using Npgsql;

namespace DapperCheck.Repositories;

public sealed class ProductRepository : IProductRepository
{
    private readonly string _connectionString;

    public ProductRepository(string connectionString)
        => _connectionString = connectionString;

    // ── Connection factory ────────────────────────────────────────────────────
    // Npgsql uses a built-in connection pool, so "new connection" is just
    // leasing an already-open socket from the pool — it is cheap.
    private NpgsqlConnection NewConn() => new(_connectionString);

    // ── SELECT all ────────────────────────────────────────────────────────────
    public async Task<IEnumerable<Product>> GetAllAsync()
    {
        const string sql = """
            SELECT id, name, category, price,
                   stock_quantity AS StockQuantity, created_at AS CreatedAt
            FROM products ORDER BY id;
            """;
        await using var conn = NewConn();
        return await conn.QueryAsync<Product>(sql);
    }

    // ── SELECT single ─────────────────────────────────────────────────────────
    public async Task<Product?> GetByIdAsync(int id)
    {
        const string sql = """
            SELECT id, name, category, price,
                   stock_quantity AS StockQuantity, created_at AS CreatedAt
            FROM products WHERE id = @Id;
            """;
        await using var conn = NewConn();
        return await conn.QuerySingleOrDefaultAsync<Product>(sql, new { Id = id });
    }

    // ── INSERT ────────────────────────────────────────────────────────────────
    public async Task<Product> InsertAsync(
        Product product,
        NpgsqlConnection? conn = null,
        NpgsqlTransaction? tx  = null)
    {
        const string sql = """
            INSERT INTO products (name, category, price, stock_quantity, created_at)
            VALUES (@Name, @Category, @Price, @StockQuantity, @CreatedAt)
            RETURNING id, name, category, price,
                      stock_quantity AS StockQuantity, created_at AS CreatedAt;
            """;

        product.CreatedAt = DateTime.UtcNow;

        // If a shared connection is provided (UoW mode) use it; otherwise open a
        // short-lived standalone connection.
        if (conn is not null)
            return await conn.QuerySingleAsync<Product>(sql, product, tx);

        await using var ownConn = NewConn();
        return await ownConn.QuerySingleAsync<Product>(sql, product);
    }

    // ── UPDATE ────────────────────────────────────────────────────────────────
    public async Task<int> UpdateAsync(
        Product product,
        NpgsqlConnection? conn = null,
        NpgsqlTransaction? tx  = null)
    {
        const string sql = """
            UPDATE products
               SET name           = @Name,
                   category       = @Category,
                   price          = @Price,
                   stock_quantity = @StockQuantity
             WHERE id = @Id;
            """;

        if (conn is not null)
            return await conn.ExecuteAsync(sql, product, tx);

        await using var ownConn = NewConn();
        return await ownConn.ExecuteAsync(sql, product);
    }

    // ── DELETE ────────────────────────────────────────────────────────────────
    public async Task<int> DeleteAsync(
        int id,
        NpgsqlConnection? conn = null,
        NpgsqlTransaction? tx  = null)
    {
        const string sql = "DELETE FROM products WHERE id = @Id;";

        if (conn is not null)
            return await conn.ExecuteAsync(sql, new { Id = id }, tx);

        await using var ownConn = NewConn();
        return await ownConn.ExecuteAsync(sql, new { Id = id });
    }
}
