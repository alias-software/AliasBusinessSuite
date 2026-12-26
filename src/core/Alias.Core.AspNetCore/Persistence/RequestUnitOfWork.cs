using System.Data;
using System.Data.Common;
using Alias.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Alias.Core.AspNetCore.Persistence;

/// <summary>
/// Request unit of work (T04 brief item 2), one per DI scope: owns the scope's single <see cref="DbConnection"/> (from the
/// host's one <see cref="NpgsqlDataSource"/>), shared by every context built from host options (<c>CoreDbContext</c>,
/// <c>CrmDbContext</c>, <c>ConnectDbContext</c>) and by the audit writer, so that one transaction covers a business change,
/// its audit row and its idempotency record. <see cref="BeginAsync"/> opens the transaction; a context joins it at its next
/// <c>SaveChanges</c> (<see cref="UnitOfWorkEnlistment"/>) and leaves it at commit or rollback. Not thread-safe (one
/// request = one logical flow). A transaction still open when the scope ends is rolled back.
/// </summary>
internal sealed class RequestUnitOfWork : IUnitOfWork, IDisposable, IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource;

    private readonly List<DbContext> _enlisted = new();

    private NpgsqlConnection? _connection;

    private DbTransaction? _transaction;

    private bool _openedHere;

    public RequestUnitOfWork(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    /// <summary>The scope's shared connection (created on first use, opened by EF or by <see cref="BeginAsync"/>).</summary>
    public DbConnection Connection => _connection ??= _dataSource.CreateConnection();

    /// <summary>The open transaction, or null.</summary>
    public DbTransaction? Transaction => _transaction;

    public async Task BeginAsync(CancellationToken cancellationToken)
    {
        if (_transaction is not null)
        {
            throw new InvalidOperationException("A unit of work is already open in this scope (no nested transactions).");
        }

        var connection = Connection;
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            _openedHere = true;
        }

        _transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        var transaction = _transaction ?? throw new InvalidOperationException("No unit of work is open in this scope.");
        try
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await EndAsync().ConfigureAwait(false);
        }
    }

    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        var transaction = _transaction ?? throw new InvalidOperationException("No unit of work is open in this scope.");
        try
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await EndAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Makes <paramref name="context"/> use the open transaction (no-op without one or when already enlisted).</summary>
    public void Enlist(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_transaction is null || context.Database.CurrentTransaction?.GetDbTransaction() == _transaction)
        {
            return;
        }

        context.Database.UseTransaction(_transaction);
        _enlisted.Add(context);
    }

    public void Dispose()
    {
        _transaction?.Dispose();
        _transaction = null;
        _enlisted.Clear();
        _connection?.Dispose();
        _connection = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_transaction is not null)
        {
            await _transaction.DisposeAsync().ConfigureAwait(false);
            _transaction = null;
        }

        _enlisted.Clear();
        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
            _connection = null;
        }
    }

    private async Task EndAsync()
    {
        foreach (var context in _enlisted)
        {
            try
            {
                context.Database.UseTransaction(null);
            }
            catch (ObjectDisposedException)
            {
                // The context ended before the unit of work: nothing to detach.
            }
        }

        _enlisted.Clear();
        if (_transaction is not null)
        {
            await _transaction.DisposeAsync().ConfigureAwait(false);
            _transaction = null;
        }

        if (_openedHere)
        {
            _openedHere = false;
            await Connection.CloseAsync().ConfigureAwait(false);
        }
    }
}
