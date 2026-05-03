using Dapper;
using DapperCheck.Models;
using Npgsql;

namespace DapperCheck.Repositories;

public sealed class OrderItemRepository : IOrderItemRepository
{
    private readonly string _connectionString;

    public OrderItemRepository(string connectionString)
        => _connectionString = connectionString;

    private NpgsqlConnection NewConn() => new(_connectionString);

    public async Task<IEnumerable<OrderItem>> GetByProductIdAsync(int productId)
    {
        const string sql = """
            SELECT id,
                   product_id   AS ProductId,
                   product_name AS ProductName,
                   quantity, unit_price AS UnitPrice,
                   ordered_at   AS OrderedAt
            FROM order_items WHERE product_id = @ProductId ORDER BY id;
            """;
        await using var conn = NewConn();
        return await conn.QueryAsync<OrderItem>(sql, new { ProductId = productId });
    }

    public async Task<OrderItem> InsertAsync(
        OrderItem item,
        NpgsqlConnection? conn = null,
        NpgsqlTransaction? tx  = null)
    {
        const string sql = """
            INSERT INTO order_items (product_id, product_name, quantity, unit_price, ordered_at)
            VALUES (@ProductId, @ProductName, @Quantity, @UnitPrice, @OrderedAt)
            RETURNING id,
                      product_id   AS ProductId,
                      product_name AS ProductName,
                      quantity, unit_price AS UnitPrice,
                      ordered_at   AS OrderedAt;
            """;

        item.OrderedAt = DateTime.UtcNow;

        if (conn is not null)
            return await conn.QuerySingleAsync<OrderItem>(sql, item, tx);

        await using var ownConn = NewConn();
        return await ownConn.QuerySingleAsync<OrderItem>(sql, item);
    }

    public async Task<int> UpdateQuantityAsync(
        int id, int newQuantity,
        NpgsqlConnection? conn = null,
        NpgsqlTransaction? tx  = null)
    {
        const string sql = "UPDATE order_items SET quantity = @Qty WHERE id = @Id;";
        var param = new { Id = id, Qty = newQuantity };

        if (conn is not null)
            return await conn.ExecuteAsync(sql, param, tx);

        await using var ownConn = NewConn();
        return await ownConn.ExecuteAsync(sql, param);
    }

    public async Task<int> DeleteAsync(
        int id,
        NpgsqlConnection? conn = null,
        NpgsqlTransaction? tx  = null)
    {
        const string sql = "DELETE FROM order_items WHERE id = @Id;";

        if (conn is not null)
            return await conn.ExecuteAsync(sql, new { Id = id }, tx);

        await using var ownConn = NewConn();
        return await ownConn.ExecuteAsync(sql, new { Id = id });
    }
}
