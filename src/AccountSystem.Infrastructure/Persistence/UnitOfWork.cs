using AccountSystem.Application.Abstractions;
using AccountSystem.Domain.Entities;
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
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var entry in _context.ChangeTracker.Entries())
        {
            if ((entry.Entity is Transfer || entry.Entity is Transaction) &&
                (entry.State == EntityState.Modified || entry.State == EntityState.Deleted))
            {
                throw new InvalidOperationException("No se permite modificar ni eliminar el historial financiero.");
            }
        }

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
        var transaction = GetCurrentTransaction();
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
