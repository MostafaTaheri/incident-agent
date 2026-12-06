using IncidentInvestigator.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace IncidentInvestigator.Infrastructure.DataAccess;

public abstract class BaseUnitOfWork(DbContext dbContext) : IUnitOfWork, IDisposable
{
    private bool _disposed;
    protected readonly DbContext DbContext = dbContext;
    protected IDbContextTransaction? Transaction;

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed && disposing) DbContext.Dispose();
        _disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        Transaction ??= await DbContext.Database.BeginTransactionAsync(cancellationToken);
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (Transaction is null)
                throw new InvalidOperationException("CommitAsync should be called only after BeginTransactionAsync.");
            await DbContext.SaveChangesAsync(cancellationToken);
            await Transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await RollbackAsync(cancellationToken);
            throw;
        }
        finally
        {
            await DisposeTransactionAsync();
        }
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        if (Transaction is null) return;
        await Transaction.RollbackAsync(cancellationToken);
        await DisposeTransactionAsync();
    }

    /// <summary>Persists pending changes without an explicit transaction (EF wraps the save in one).</summary>
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        await DbContext.SaveChangesAsync(cancellationToken);

    private async Task DisposeTransactionAsync()
    {
        if (Transaction is null) return;
        await Transaction.DisposeAsync();
        Transaction = null;
    }
}
