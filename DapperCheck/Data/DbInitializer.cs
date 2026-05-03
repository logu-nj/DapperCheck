using Npgsql;

namespace DapperCheck.Data;

/// <summary>
/// Creates the required tables when the app runs for the first time.
/// Safe to call repeatedly (uses CREATE TABLE IF NOT EXISTS).
/// </summary>
public static class DbInitializer
{
    public static async Task EnsureCreatedAsync(string connectionString)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS products (
                id             SERIAL PRIMARY KEY,
                name           VARCHAR(200)   NOT NULL,
                category       VARCHAR(100)   NOT NULL,
                price          NUMERIC(10, 2) NOT NULL,
                stock_quantity INT            NOT NULL DEFAULT 0,
                created_at     TIMESTAMPTZ    NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS order_items (
                id           SERIAL PRIMARY KEY,
                product_id   INT            NOT NULL REFERENCES products(id),
                product_name VARCHAR(200)   NOT NULL,
                quantity     INT            NOT NULL,
                unit_price   NUMERIC(10, 2) NOT NULL,
                ordered_at   TIMESTAMPTZ    NOT NULL DEFAULT NOW()
            );
            """;

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();

        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();

        Console.WriteLine("✅  Schema ready (products + order_items tables).");
    }
}
