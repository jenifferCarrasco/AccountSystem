using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Common.Interfaces;
using AccountSystem.Domain.Entities;
using AccountSystem.Infrastructure;
using AccountSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountSystem.IntegrationTests.Persistence;

internal class TestCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; } = Guid.NewGuid();
}

public class AuditTests
{
    private class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public int Calls { get; private set; }

        public override DateTimeOffset GetUtcNow()
        {
            Calls++;
            return Now;
        }
    }

    private readonly TestClock _clock = new TestClock();
    private readonly TestCurrentUser _user = new TestCurrentUser();

    private AccountDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AccountDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        return new AccountDbContext(options, _clock, _user);
    }

    [Fact]
    public async Task CreationUsesOneInstantAndUpdatePreservesCreation()
    {
        using var db = CreateContext();
        var creator = _user.UserId;
        var customer = new Customer { LastUpdatedById = Guid.NewGuid(), LastUpdatedDate = DateTimeOffset.UtcNow };
        var transfer = new Transfer();
        var movement = new Transaction();
        db.AddRange(customer, transfer, movement);
        db.SaveChanges();
        Assert.Equal(1, _clock.Calls);
        foreach (var row in new ICreationAudit[] { customer, transfer, movement })
        {
            Assert.Equal(creator, row.CreatedById);
            Assert.Equal(_clock.Now, row.CreatedDate);
        }
        Assert.Null(customer.LastUpdatedById);
        Assert.Null(customer.LastUpdatedDate);
        var id = customer.Id;
        Assert.NotEqual(Guid.Empty, id);
        _clock.Now = _clock.Now.AddDays(1);
        _user.UserId = Guid.NewGuid();
        customer.FirstName = "Ana";
        customer.CreatedById = Guid.NewGuid();
        customer.CreatedDate = _clock.Now;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.Customers.SingleAsync();
        Assert.Equal(id, saved.Id);
        Assert.Equal(creator, saved.CreatedById);
        Assert.Equal(DateTimeOffset.UnixEpoch, saved.CreatedDate);
        Assert.Equal(_user.UserId, saved.LastUpdatedById);
        Assert.Equal(_clock.Now, saved.LastUpdatedDate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000-0000-0000-0000-000000000001")]
    public async Task InvalidIdentityCannotWrite(string? id)
    {
        using var db = CreateContext();
        _user.UserId = id == null ? null : Guid.Parse(id);
        db.Add(new Customer());
        Assert.Throws<UnauthorizedAccessException>(() => db.SaveChanges());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => db.SaveChangesAsync());
        Assert.Empty(await db.Customers.ToListAsync());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task FinancialHistoryIsProtectedOnBothSavePaths(bool transfer, bool delete)
    {
        using var db = CreateContext();
        object row = transfer ? new Transfer() : new Transaction();
        db.Add(row);
        await db.SaveChangesAsync();
        if (delete)
            db.Remove(row);
        else
            db.Entry(row).Property("Amount").CurrentValue = 100m;

        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AccountWithFundsCannotBeDeleted(bool directFlag)
    {
        using var db = CreateContext();
        var account = new Account { Balance = 15m, RowVersion = new byte[8] };
        db.Add(account);
        db.SaveChanges();
        if (directFlag)
        {
            account.Balance = 0;
            account.IsDelete = true;
        }
        else
            db.Remove(account);

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.Equal(15m, (await db.Accounts.SingleAsync()).Balance);
    }

    [Fact]
    public void TrackedIdentifierCannotBeChanged()
    {
        using var db = CreateContext();
        var customer = new Customer();
        db.Add(customer);
        db.SaveChanges();
        customer.Id = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task HistoricalProjectionsKeepMovementsAndTransfersAfterAccountDeletion()
    {
        using var provider = new ServiceCollection()
            .AddInfrastructure("Server=localhost;Database=AccountSystemTestsDb;Integrated Security=True")
            .AddScoped(_ => CreateContext())
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountDbContext>();
        var source = new Account { AccountNumber = "001", Customer = new Customer(), RowVersion = new byte[8] };
        var destination = new Account { AccountNumber = "002", RowVersion = new byte[8] };
        var transfer = new Transfer { SourceAccount = source, DestinationAccount = destination };
        db.Add(new Transaction { Account = source, Transfer = transfer });
        await db.SaveChangesAsync();
        db.Remove(source);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var accounts = services.GetRequiredService<IRepositoryAsync<Account>>();
        Assert.False(await accounts.AnyAsync(x => x.Id == source.Id));
        var transfers = services.GetRequiredService<IRepositoryAsync<Transfer>>();
        Assert.Equal("001", await transfers.FindAsync(x => x.Id == transfer.Id, x => x.SourceAccount.AccountNumber));
        var movements = services.GetRequiredService<IRepositoryAsync<Transaction>>();
        var page = await movements.ListAsync(x => x.AccountId == source.Id, query => query.OrderBy(x => x.Id),
            x => x.Account.AccountNumber, new PaginationParameters());
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("001", Assert.Single(page.Items));
    }

    [Fact]
    public async Task SoftDeleteAuditsChangesAndKeepsInactiveRowsVisible()
    {
        using var db = CreateContext();
        var customer = new Customer { FirstName = "Ana" };
        var account = new Account { Customer = customer, RowVersion = new byte[8] };
        var inactive = new Customer { IsActive = false };
        db.AddRange(account, new Account { Customer = inactive, IsActive = false, RowVersion = new byte[8] });
        await db.SaveChangesAsync();
        var creator = _user.UserId;
        _clock.Now = _clock.Now.AddDays(1);
        _user.UserId = Guid.NewGuid();
        customer.FirstName = "Cambio pendiente";
        db.Remove(account);
        db.Remove(customer);
        db.SaveChanges();
        db.ChangeTracker.Clear();

        Assert.Equal(inactive.Id, (await db.Customers.SingleAsync()).Id);
        Assert.False((await db.Accounts.SingleAsync()).IsActive);
        var deleted = await db.Customers.IgnoreQueryFilters().SingleAsync(x => x.Id == customer.Id);
        var removed = await db.Accounts.IgnoreQueryFilters().SingleAsync(x => x.Id == account.Id);
        Assert.Equal("Ana", deleted.FirstName);
        Assert.True(deleted.IsDelete && !deleted.IsActive);
        Assert.True(removed.IsDelete && !removed.IsActive);
        foreach (var row in new IAuditable[] { deleted, removed })
        {
            Assert.Equal(creator, row.CreatedById);
            Assert.Equal(DateTimeOffset.UnixEpoch, row.CreatedDate);
            Assert.Equal(_user.UserId, row.LastUpdatedById);
            Assert.Equal(_clock.Now, row.LastUpdatedDate);
        }
    }
}
