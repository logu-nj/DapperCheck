using DapperCheck.Models;
using Npgsql;

namespace DapperCheck.Repositories;

/// <summary>
/// All product operations — can be driven by an external connection + transaction
/// (UoW mode) OR open their own connection (standalone mode).
/// </summary>
public interface IProductRepository
{
    Task<IEnumerable<Product>> GetAllAsync();
    Task<Product?> GetByIdAsync(int id);

    /// <summary>Inserts one product and returns the persisted row.</summary>
    Task<Product> InsertAsync(Product product,
        NpgsqlConnection? conn = null, NpgsqlTransaction? tx = null);

    /// <summary>Updates name / category / price / stock and returns rows affected.</summary>
    Task<int> UpdateAsync(Product product,
        NpgsqlConnection? conn = null, NpgsqlTransaction? tx = null);

    /// <summary>Deletes by id and returns rows affected.</summary>
    Task<int> DeleteAsync(int id,
        NpgsqlConnection? conn = null, NpgsqlTransaction? tx = null);
}
