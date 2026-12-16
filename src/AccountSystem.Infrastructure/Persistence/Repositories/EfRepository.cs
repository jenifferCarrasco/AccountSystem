using System.Linq.Expressions;
using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Common.Entities;
using AccountSystem.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AccountSystem.Infrastructure.Persistence.Repositories;

internal class EfRepository<TEntity> : IRepositoryAsync<TEntity> where TEntity : BaseEntity
{
    private readonly AccountDbContext _context;

    public EfRepository(AccountDbContext context)
    {
        _context = context;
    }

    private DbSet<TEntity> Entities => _context.Set<TEntity>();

    private IQueryable<TEntity> ReadOnly()
    {
        var query = Entities.AsNoTracking();
        if (typeof(TEntity) == typeof(Transfer) || typeof(TEntity) == typeof(Transaction))
            return query.WithHistoricalAccounts();

        return query;
    }

    public Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
    {
        return ReadOnly().AnyAsync(predicate, cancellationToken);
    }

    public Task<bool> AnyIncludingDeletedAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
    {
        return Entities.AsNoTracking()
            .WithHistoricalAccounts()
            .AnyAsync(predicate, cancellationToken);
    }

    public Task<TResult?> FindAsync<TResult>(Expression<Func<TEntity, bool>> predicate,
        Expression<Func<TEntity, TResult>> projection, CancellationToken cancellationToken = default)
        where TResult : class
    {
        return ReadOnly().Where(predicate).Select(projection)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<Page<TResult>> ListAsync<TResult>(Expression<Func<TEntity, bool>> predicate,
        Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> order,
        Expression<Func<TEntity, TResult>> projection, PaginationParameters pagination,
        CancellationToken cancellationToken = default)
    {
        var number = pagination.PageNumber;
        var size = pagination.PageSize;
        if (number < 1 || size < 1 || size > 100 || (long)(number - 1) * size > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(pagination), "La página o su tamaño están fuera del rango permitido.");

        var query = ReadOnly().Where(predicate);
        var total = await query.LongCountAsync(cancellationToken);
        var items = await order(query).Skip((number - 1) * size).Take(size)
            .Select(projection).ToListAsync(cancellationToken);

        return new Page<TResult>
        {
            Items = items,
            PageNumber = number,
            PageSize = size,
            TotalCount = total
        };
    }

    public Task<List<TEntity>> GetForUpdateAsync(Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        return Entities.AsTracking().Where(predicate).ToListAsync(cancellationToken);
    }

    public void Add(TEntity entity)
    {
        Entities.Add(entity);
    }

    public void Update(TEntity entity)
    {
        if (entity is not AuditableEntity)
            throw new InvalidOperationException("El historial financiero no admite modificaciones.");

        var entry = _context.Entry(entity);
        if (entry.State != EntityState.Unchanged && entry.State != EntityState.Modified)
            throw new InvalidOperationException("La actualización requiere un registro existente cargado en el contexto actual.");

        entry.DetectChanges();
    }
}
