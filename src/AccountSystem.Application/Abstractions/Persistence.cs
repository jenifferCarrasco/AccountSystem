using System.Linq.Expressions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Common.Entities;

namespace AccountSystem.Application.Abstractions;

public interface IRepositoryAsync<TEntity> where TEntity : BaseEntity
{
    Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);

    Task<bool> AnyIncludingDeletedAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);

    Task<TResult?> FindAsync<TResult>(Expression<Func<TEntity, bool>> predicate,
        Expression<Func<TEntity, TResult>> projection, CancellationToken cancellationToken = default)
        where TResult : class;

    Task<Page<TResult>> ListAsync<TResult>(Expression<Func<TEntity, bool>> predicate,
        Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> order,
        Expression<Func<TEntity, TResult>> projection, PaginationParameters pagination,
        CancellationToken cancellationToken = default);

    Task<List<TEntity>> GetForUpdateAsync(Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default);

    void Add(TEntity entity);
    void Update(TEntity entity);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task BeginTransactionAsync(CancellationToken cancellationToken = default);
    Task CommitTransactionAsync(CancellationToken cancellationToken = default);
    Task RollbackTransactionAsync(CancellationToken cancellationToken = default);
}
