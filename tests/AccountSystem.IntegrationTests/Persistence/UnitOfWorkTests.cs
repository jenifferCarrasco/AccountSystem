using AccountSystem.Application.Abstractions;
using AccountSystem.Domain.Entities;
using AccountSystem.Infrastructure;
using AccountSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace AccountSystem.IntegrationTests.Persistence;

public class UnitOfWorkTests : IDisposable
{
    private readonly TestTransaction _transaction = new TestTransaction();
    private readonly TestContext _context;
    private readonly ServiceProvider _provider;
    private readonly IUnitOfWork _unit;

    public UnitOfWorkTests()
    {
        _context = new TestContext(_transaction);
        _provider = new ServiceCollection()
            .AddInfrastructure("Server=localhost;Database=AccountSystemTestsDb;Integrated Security=True")
            .AddScoped<AccountDbContext>(_ => _context)
            .BuildServiceProvider();
        _unit = _provider.GetRequiredService<IUnitOfWork>();
    }

    [Fact]
    public async Task FailedRollbackIgnoresCancellationClearsTrackingAndDisposes()
    {
        _context.Add(new Account());
        _transaction.RollbackError = new InvalidOperationException("Rollback");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _unit.RollbackTransactionAsync(new CancellationToken(true)));

        Assert.Same(_transaction.RollbackError, error);
        Assert.Equal(1, _transaction.Rollbacks);
        Assert.False(_transaction.RollbackToken.CanBeCanceled);
        Assert.Empty(_context.ChangeTracker.Entries());
        Assert.Equal(1, _transaction.Disposals);
    }

    [Fact]
    public async Task StandaloneRollbackPropagatesDisposalFailure()
    {
        _transaction.DisposeError = new InvalidOperationException("Dispose");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _unit.RollbackTransactionAsync());
        Assert.Same(_transaction.DisposeError, error);
    }

    [Fact]
    public async Task FailedCommitLeavesTransactionAvailableForRollback()
    {
        _transaction.CommitError = new InvalidOperationException("Commit");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _unit.CommitTransactionAsync());
        Assert.Same(_transaction.CommitError, error);
        Assert.Equal(0, _transaction.Disposals);
        Assert.Equal(0, _transaction.Rollbacks);

        await _unit.RollbackTransactionAsync(CancellationToken.None);

        Assert.Equal(1, _transaction.Rollbacks);
        Assert.Equal(1, _transaction.Disposals);
    }

    [Fact]
    public async Task DisposalFailureAfterCommitPropagatesWithoutRollback()
    {
        _transaction.DisposeError = new InvalidOperationException("Dispose");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _unit.CommitTransactionAsync());
        Assert.Same(_transaction.DisposeError, error);
        Assert.Equal(1, _transaction.Commits);
        Assert.Equal(1, _transaction.Disposals);
        Assert.Equal(0, _transaction.Rollbacks);
    }

    public void Dispose() => _provider.Dispose();

    private class TestContext : AccountDbContext
    {
        public TestContext(TestTransaction transaction)
            : base(new DbContextOptionsBuilder<AccountDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
                TimeProvider.System, new TestCurrentUser())
        {
            Database = new TestDatabase(this, transaction);
        }

        public override DatabaseFacade Database { get; }
    }

    private class TestDatabase : DatabaseFacade
    {
        public TestDatabase(DbContext context, IDbContextTransaction transaction) : base(context)
        {
            CurrentTransaction = transaction;
        }

        public override IDbContextTransaction CurrentTransaction { get; }
    }

    private class TestTransaction : IDbContextTransaction
    {
        public Guid TransactionId { get; } = Guid.NewGuid();
        public Exception? CommitError { get; set; }
        public Exception? RollbackError { get; set; }
        public Exception? DisposeError { get; set; }
        public int Commits { get; private set; }
        public int Disposals { get; private set; }
        public int Rollbacks { get; private set; }
        public CancellationToken RollbackToken { get; private set; }

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            Commits++;
            return CommitError == null ? Task.CompletedTask : Task.FromException(CommitError);
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            Rollbacks++;
            RollbackToken = cancellationToken;
            return RollbackError == null ? Task.CompletedTask : Task.FromException(RollbackError);
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return DisposeError == null ? ValueTask.CompletedTask : ValueTask.FromException(DisposeError);
        }

        public void Commit() => throw new NotSupportedException();
        public void Rollback() => throw new NotSupportedException();
        public void Dispose() { }
    }
}
