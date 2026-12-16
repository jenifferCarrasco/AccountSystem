using AccountSystem.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AccountSystem.Infrastructure.Persistence;

internal class UnitOfWork : IUnitOfWork
{
    private readonly AccountDbContext _context;

    public UnitOfWork(AccountDbContext context)
    {
        _context = context;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }

    public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction != null)
            throw new InvalidOperationException("Ya existe una transacción activa.");

        await _context.Database.BeginTransactionAsync(cancellationToken);
    }

    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = GetCurrentTransaction();

        await transaction.CommitAsync(cancellationToken);
        await transaction.DisposeAsync();
    }

    public async Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = _context.Database.CurrentTransaction;

        if (transaction == null)
            return;

        try
        {
            // La cancelación de la solicitud no debe interrumpir la reversión.
            await transaction.RollbackAsync(CancellationToken.None);
        }
        finally
        {
            _context.ChangeTracker.Clear();
            await transaction.DisposeAsync();
        }
    }

    private IDbContextTransaction GetCurrentTransaction()
    {
        return _context.Database.CurrentTransaction
            ?? throw new InvalidOperationException("No hay una transacción activa.");
    }
}
