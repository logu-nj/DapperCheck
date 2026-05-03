using DapperCheck.Repositories;
using Npgsql;

namespace DapperCheck.UnitOfWork;

/// <summary>
/// Opens ONE connection and ONE transaction.
/// All repositories injected here share them, so every operation
/// in a single business request is atomic — all commit or all rollback.
///
/// Usage:
///   await using var uow = await UnitOfWork.CreateAsync(connectionString);
///   await uow.Products.InsertAsync(p, uow.Connection, uow.Transaction);
///   await uow.OrderItems.InsertAsync(o, uow.Connection, uow.Transaction);
///   await uow.CommitAsync();
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    // Exposed so callers can pass them directly into repository methods.
    public NpgsqlConnection  Connection  { get; }
    public NpgsqlTransaction Transaction { get; private set; } = null!;

    public IProductRepository   Products   { get; }
    public IOrderItemRepository OrderItems { get; }

    private bool _committed;

    private UnitOfWork(
        NpgsqlConnection conn,
        IProductRepository products,
        IOrderItemRepository orderItems)
    {
        Connection = conn;
        Products   = products;
        OrderItems = orderItems;
    }

    // ── Factory – async because opening a connection is I/O ──────────────────
    public static async Task<UnitOfWork> CreateAsync(
        string connectionString,
        CancellationToken ct = default)
    {
        var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);

        var uow = new UnitOfWork(
            conn,
            products:   new ProductRepository(connectionString),
            orderItems: new OrderItemRepository(connectionString));

        uow.Transaction = await conn.BeginTransactionAsync(ct);
        return uow;
    }

    // ── Commit ────────────────────────────────────────────────────────────────
    public async Task CommitAsync(CancellationToken ct = default)
    {
        await Transaction.CommitAsync(ct);
        _committed = true;
    }

    // ── Explicit rollback (optional — DisposeAsync rolls back automatically) ──
    public async Task RollbackAsync(CancellationToken ct = default)
    {
        await Transaction.RollbackAsync(ct);
        _committed = true; // prevent double-rollback in DisposeAsync
    }

    // ── Cleanup – rolls back automatically if CommitAsync was never called ────
    public async ValueTask DisposeAsync()
    {
        if (!_committed)
        {
            try { await Transaction.RollbackAsync(); }
            catch { /* swallow — connection might already be broken */ }
        }

        await Transaction.DisposeAsync();
        await Connection.DisposeAsync();
    }
}
