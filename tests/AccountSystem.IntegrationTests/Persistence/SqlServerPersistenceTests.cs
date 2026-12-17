using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Entities;
using AccountSystem.Domain.Enums;
using AccountSystem.Infrastructure;
using AccountSystem.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AccountSystem.IntegrationTests.Persistence;

public class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("ACCOUNT_SYSTEM_SQL_TESTS") != "1")
            Skip = "Requiere AccountSystemTestsDb en SQL Express y ACCOUNT_SYSTEM_SQL_TESTS=1.";
    }
}

public class SqlServerPersistenceTests
{
    private const string Connection = @"Server=localhost\SQLEXPRESS;Database=AccountSystemTestsDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
    private readonly TestCurrentUser _user = new TestCurrentUser();
    private readonly List<string> _commands = new List<string>();

    private ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(_user);
        services.AddInfrastructure(Connection);
        services.ConfigureDbContext<AccountDbContext>(options =>
            options.LogTo(_commands.Add, new[] { RelationalEventId.CommandExecuted }));
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static Account NewAccount(decimal balance)
    {
        return new Account
        {
            AccountNumber = Guid.NewGuid().ToString("N").Substring(0, 20),
            Balance = balance,
            Customer = new Customer
            {
                Identification = Guid.NewGuid().ToString("N")[..20],
                FirstName = "Ana",
                LastName = "Prueba"
            }
        };
    }

    [SqlServerFact]
    public async Task AccountPreservesCreationAuditAndRejectsStaleVersionsAndFundedDeletion()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var account = NewAccount(12.34m);
        var creator = _user.UserId;
        db.Add(account);
        Assert.NotEqual(Guid.Empty, account.Id);
        await db.SaveChangesAsync();
        var created = account.CreatedDate;
        Assert.Equal(account.Customer.CreatedDate, created);
        Assert.Equal(creator, account.CreatedById);
        Assert.Null(account.LastUpdatedDate);
        var version = account.RowVersion;
        Assert.Equal(8, version.Length);
        _user.UserId = Guid.NewGuid();
        account.CreatedById = Guid.NewGuid();
        account.CreatedDate = DateTimeOffset.UnixEpoch;
        account.IsActive = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.Accounts.SingleAsync(x => x.Id == account.Id);
        Assert.False(saved.IsActive);
        Assert.Equal(12.34m, saved.Balance);
        Assert.Equal(creator, saved.CreatedById);
        Assert.Equal(created, saved.CreatedDate);
        Assert.Equal(_user.UserId, saved.LastUpdatedById);
        Assert.NotNull(saved.LastUpdatedDate);
        Assert.NotEqual(version, saved.RowVersion);

        db.Entry(saved).Property(x => x.RowVersion).OriginalValue = version;
        saved.IsActive = true;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Remove(await db.Accounts.SingleAsync(x => x.Id == account.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task HistoricalReadsKeepDeletedAccountAndNormalReadsExcludeIt()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AccountDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var source = NewAccount(0m);
        var destination = NewAccount(25m);
        var transfer = new Transfer
        {
            SourceAccount = source, DestinationAccount = destination,
            IdempotencyKey = Guid.NewGuid(), Amount = 25m
        };
        var debit = new Transaction
        {
            Account = source, Type = TransactionType.Debit, Amount = 25m, Description = "Débito"
        };
        transfer.Transactions.Add(debit);
        transfer.Transactions.Add(new Transaction
        {
            Account = destination, Type = TransactionType.Credit, Amount = 25m,
            BalanceAfter = 25m, Description = "Crédito"
        });
        db.Add(transfer);
        await db.SaveChangesAsync();
        Assert.Equal(transfer.CreatedDate, debit.CreatedDate);
        Assert.Equal(_user.UserId, debit.CreatedById);
        db.Remove(source);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var accounts = services.GetRequiredService<IRepositoryAsync<Account>>();
        Assert.False(await accounts.AnyAsync(x => x.Id == source.Id));
        Assert.Contains("[IsDelete]", _commands.Last());
        var deleted = await db.Accounts.IgnoreQueryFilters().SingleAsync(x => x.Id == source.Id);
        Assert.True(deleted.IsDelete);
        Assert.False(deleted.IsActive);
        Assert.Equal(_user.UserId, deleted.LastUpdatedById);
        var history = services.GetRequiredService<IRepositoryAsync<Transaction>>();
        var page = await history.ListAsync(x => x.AccountId == source.Id, q => q.OrderBy(x => x.Id),
            x => x.Account.AccountNumber, new PaginationParameters());
        Assert.Equal(source.AccountNumber, Assert.Single(page.Items));
        Assert.Contains("INNER JOIN", _commands.Last());
        Assert.DoesNotContain("[IsDelete]", _commands.Last());
        var transfers = services.GetRequiredService<IRepositoryAsync<Transfer>>();
        Assert.Equal(source.AccountNumber, await transfers.FindAsync(x => x.Id == transfer.Id,
            x => x.SourceAccount.AccountNumber));
        Assert.DoesNotContain("[IsDelete]", _commands.Last());

        var savedTransfer = await db.Transfers.SingleAsync(x => x.Id == transfer.Id);
        savedTransfer.Amount = 30m;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Remove(await db.Transactions.SingleAsync(x => x.Id == debit.Id));
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();

        await AssertSqlError(db, 2601, $@"INSERT dbo.Transfers
            (Id,SourceAccountId,DestinationAccountId,Amount,IdempotencyKey,CreatedById,CreatedDate)
            SELECT NEWID(),SourceAccountId,DestinationAccountId,Amount,IdempotencyKey,CreatedById,CreatedDate
            FROM dbo.Transfers WHERE Id={transfer.Id}");
        await AssertSqlError(db, 2601, $@"UPDATE dbo.Transactions SET Type=2 WHERE Id={debit.Id}");
        await AssertSqlError(db, 2601, $@"UPDATE dbo.Transactions SET AccountId={destination.Id} WHERE Id={debit.Id}");
        await AssertSqlError(db, 547, $"UPDATE dbo.Transactions SET Type=3 WHERE Id={debit.Id}");
        await AssertSqlError(db, 547, $"UPDATE dbo.Transfers SET Amount=0 WHERE Id={transfer.Id}");
        await AssertSqlError(db, 547, $"UPDATE dbo.Transfers SET DestinationAccountId=SourceAccountId WHERE Id={transfer.Id}");
        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task SqlServerRejectsInvalidKeysDuplicateNumbersAndNegativeBalances()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var account = NewAccount(15m);
        db.Add(account);
        await db.SaveChangesAsync();

        await AssertSqlError(db, 2601, $"INSERT dbo.Accounts (Id,CustomerId,AccountNumber,CreatedById,CreatedDate) VALUES (NEWID(),{account.CustomerId},{account.AccountNumber},NEWID(),SYSDATETIMEOFFSET())");
        await AssertSqlError(db, 2627, $"INSERT dbo.Customers (Id,Identification,FirstName,LastName,CreatedById,CreatedDate) VALUES ({account.CustomerId},'OTRA','Ana','Prueba',NEWID(),SYSDATETIMEOFFSET())");
        await AssertSqlError(db, 547, $"UPDATE dbo.Accounts SET CustomerId=NEWID() WHERE Id={account.Id}");
        await AssertSqlError(db, 547, $"UPDATE dbo.Accounts SET Balance=-1 WHERE Id={account.Id}");
        await AssertSqlError(db, 547, $"UPDATE dbo.Accounts SET IsActive=0, IsDelete=1 WHERE Id={account.Id}");
        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task CustomerIdentificationIsRequiredNonBlankAndUnique()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var customer = NewAccount(0m).Customer;
        db.Add(customer);
        await db.SaveChangesAsync();

        await AssertSqlError(db, 2601, $"INSERT dbo.Customers (Id,Identification,FirstName,LastName,CreatedById,CreatedDate) VALUES (NEWID(),{customer.Identification},'Ana','Prueba',NEWID(),SYSDATETIMEOFFSET())");
        await AssertSqlError(db, 515, $"UPDATE dbo.Customers SET Identification=NULL WHERE Id={customer.Id}");
        await AssertSqlError(db, 547, $"UPDATE dbo.Customers SET Identification='' WHERE Id={customer.Id}");
        await AssertSqlError(db, 547, $"UPDATE dbo.Customers SET Identification=' ' + CHAR(9) WHERE Id={customer.Id}");
        await transaction.RollbackAsync();
    }

    private static async Task AssertSqlError(AccountDbContext db, int number, FormattableString sql)
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(sql));
        Assert.Equal(number, error.Number);
    }
}
