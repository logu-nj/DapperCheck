using DapperCheck.Repositories;

namespace DapperCheck.UnitOfWork;

/// <summary>
/// Wraps a single NpgsqlConnection + NpgsqlTransaction so all repositories
/// in one business request share the exact same connection and transaction.
/// </summary>
public interface IUnitOfWork : IAsyncDisposable
{
    IProductRepository  Products  { get; }
    IOrderItemRepository OrderItems { get; }

    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
