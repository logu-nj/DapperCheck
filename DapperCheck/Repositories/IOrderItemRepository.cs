using DapperCheck.Models;
using Npgsql;

namespace DapperCheck.Repositories;

public interface IOrderItemRepository
{
    Task<IEnumerable<OrderItem>> GetByProductIdAsync(int productId);

    Task<OrderItem> InsertAsync(OrderItem item,
        NpgsqlConnection? conn = null, NpgsqlTransaction? tx = null);

    Task<int> UpdateQuantityAsync(int id, int newQuantity,
        NpgsqlConnection? conn = null, NpgsqlTransaction? tx = null);

    Task<int> DeleteAsync(int id,
        NpgsqlConnection? conn = null, NpgsqlTransaction? tx = null);
}
