using AccountSystem.Application.Abstractions;
using AccountSystem.Domain.Entities;
using AccountSystem.Infrastructure;
using AccountSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountSystem.IntegrationTests.Persistence;

public class PersistenceTests
{
    private static ServiceProvider CreateProvider()
    {
        return new ServiceCollection()
            .AddScoped<ICurrentUser, TestCurrentUser>()
            .AddInfrastructure("Server=localhost;Database=AccountSystemTestsDb;Integrated Security=True")
            .BuildServiceProvider(validateScopes: true);
    }

    [Fact]
    public async Task RepositoriesAndUnitOfWorkShareContextOnlyWithinScope()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<AccountDbContext>();
        var accounts = services.GetRequiredService<IRepositoryAsync<Account>>();
        var transfers = services.GetRequiredService<IRepositoryAsync<Transfer>>();
        var unit = services.GetRequiredService<IUnitOfWork>();

        var account = new Account();
        var transfer = new Transfer();
        accounts.Add(account);
        transfers.Add(transfer);
        Assert.Same(account, Assert.Single(context.Accounts.Local));
        Assert.Same(transfer, Assert.Single(context.Transfers.Local));

        context.Entry(transfer).State = EntityState.Unchanged;
        transfer.Amount = 10m;
        await Assert.ThrowsAsync<InvalidOperationException>(() => unit.SaveChangesAsync());

        using var other = provider.CreateScope();
        var otherContext = other.ServiceProvider.GetRequiredService<AccountDbContext>();
        Assert.NotSame(context, otherContext);
        Assert.Empty(otherContext.ChangeTracker.Entries());
        Assert.Equal(0, await other.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync());
    }

    [Fact]
    public async Task CommitRequiresAnActiveTransaction()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unit.CommitTransactionAsync());
    }

    [Fact]
    public async Task RollbackWithoutTransactionLeavesTrackedChangesIntact()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var context = scope.ServiceProvider.GetRequiredService<AccountDbContext>();
        var account = new Account();
        context.Accounts.Add(account);

        await unit.RollbackTransactionAsync();

        Assert.Equal(EntityState.Added, context.Entry(account).State);
    }

    [Fact]
    public async Task FinancialHistoryCannotBeUpdatedOrDeleted()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<AccountDbContext>();
        var repository = services.GetRequiredService<IRepositoryAsync<Transaction>>();
        var movement = new Transaction { Id = Guid.NewGuid() };
        context.Attach(movement);

        Assert.Throws<InvalidOperationException>(() => repository.Update(movement));
        context.Remove(movement);
        var unit = services.GetRequiredService<IUnitOfWork>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => unit.SaveChangesAsync());
    }
}
