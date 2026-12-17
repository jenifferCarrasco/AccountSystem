using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AccountSystem.API.Security;
using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Application.Features.Transactions;
using AccountSystem.Domain.Enums;
using AccountSystem.Domain.Entities;
using AccountSystem.Infrastructure.Persistence;
using AccountSystem.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace AccountSystem.IntegrationTests.Api;

[CollectionDefinition("Historial SQL", DisableParallelization = true)]
public class TransactionHistoryCollection
{
}

[Collection("Historial SQL")]
public class TransactionsTests
{
    private readonly DevelopmentJwtTestTokens _tokens = new DevelopmentJwtTestTokens();
    private readonly ITestOutputHelper _output;

    public TransactionsTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private WebApplicationFactory<Program> CreateFactory(Action<IServiceCollection>? configure = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.PostConfigure<JwtBearerOptions>(SecurityConfiguration.DevelopmentScheme, _tokens.Configure);
                configure?.Invoke(services);
            });
        });
    }

    private void Authenticate(HttpClient client, string role)
    {
        var token = _tokens.Create(role, Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private const string Url = "/api/accounts/20000000-0000-4000-8000-000000000001/transactions";

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Guest", 403)]
    [InlineData("Operator", 500)]
    public async Task HandlesAccessAndUnexpectedErrors(string? role, int status)
    {
        using var factory = CreateFactory(services =>
            services.AddScoped<IRepositoryAsync<Account>>(_ => throw new InvalidOperationException("Dato privado")));
        using var client = factory.CreateClient();
        if (role != null)
            Authenticate(client, role);
        using var response = await client.GetAsync(Url);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.DoesNotContain("Dato privado", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("?pageNumber=0")]
    [InlineData("?pageSize=101")]
    [InlineData("?type=3")]
    [InlineData("?startDate=incorrecta")]
    [InlineData("?startDate=2026-02-02&endDate=2026-01-01")]
    public async Task RejectsInvalidFilters(string filters)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client, "Operator");
        using var response = await client.GetAsync(Url + filters);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [SqlServerFact]
    public async Task ReturnsOnlyTheRequestedHistoryIncludingClosedAccounts()
    {
        const string connectionString = @"Server=localhost\SQLEXPRESS;Database=AccountSystemTestsDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var commands = new List<string>();
        var options = new DbContextOptionsBuilder<AccountDbContext>().UseSqlServer(connection)
            .LogTo(commands.Add, new[] { RelationalEventId.CommandExecuted }).Options;

        using var factory = CreateFactory(services => services.AddScoped(provider =>
        {
            var db = new AccountDbContext(options, TimeProvider.System, provider.GetRequiredService<ICurrentUser>());
            db.Database.UseTransaction(transaction);
            return db;
        }));
        using var client = factory.CreateClient();
        var clock = new TestClock { Now = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero) };
        await using var seed = new AccountDbContext(options, clock, new TestCurrentUser());
        await seed.Database.UseTransactionAsync(transaction);
        Account NewAccount(string number) => new Account
        {
            AccountNumber = number, Customer = new Customer { Identification = number, FirstName = "Ana", LastName = "Rosario" }
        };
        var account = NewAccount("81001");
        var other = NewAccount("81002");
        var empty = NewAccount("81003");
        seed.Add(empty);
        for (var i = 1; i <= 21; i++)
        {
            var transfer = new Transfer
            {
                SourceAccount = i % 2 == 1 ? account : other,
                DestinationAccount = i % 2 == 1 ? other : account,
                IdempotencyKey = Guid.NewGuid(), Amount = 10m
            };
            transfer.Transactions.Add(new Transaction
            {
                Account = transfer.SourceAccount, Amount = 10m, Type = TransactionType.Debit,
                Description = "Débito"
            });
            transfer.Transactions.Add(new Transaction
            {
                Account = transfer.DestinationAccount, Amount = 10m, Type = TransactionType.Credit,
                Description = "Crédito", BalanceAfter = 10m
            });
            seed.Add(transfer);
            if (i == 11)
            {
                await seed.SaveChangesAsync();
                clock.Now = clock.Now.AddDays(1);
            }
        }
        await seed.SaveChangesAsync();

        async Task<Page<TransactionDto>> Read(Guid id, string filters = "")
        {
            commands.Clear();
            var page = await client.GetFromJsonAsync<Page<TransactionDto>>(
                $"/api/accounts/{id}/transactions{filters}");
            Assert.NotNull(page);
            Assert.Equal(3, commands.Count);
            Assert.Contains("EXISTS", commands[0]);
            Assert.DoesNotContain("IsDelete", commands[0]);
            Assert.Contains("COUNT_BIG", commands[1]);
            Assert.Contains("WHERE [t].[AccountId] =", commands[2]);
            Assert.Contains("ORDER BY [t].[CreatedDate] DESC, [t].[Id] DESC", commands[2]);
            Assert.Contains("OFFSET", commands[2]);
            Assert.Contains("FETCH NEXT", commands[2]);
            Assert.DoesNotContain("CreatedById", commands[2]);
            Assert.All(page.Items, item => Assert.Equal(id, item.AccountId));
            return page;
        }

        Authenticate(client, "Administrator");
        var first = await Read(account.Id);
        Assert.Equal(1, first.PageNumber);
        Assert.Equal(10, first.PageSize);
        Assert.Equal(10, first.Items.Count);
        Assert.Equal(21, first.TotalCount);
        Assert.Equal(3, first.TotalPages);
        Authenticate(client, "Operator");
        var second = await Read(account.Id, "?pageNumber=2");
        var last = await Read(account.Id, "?pageNumber=3");
        Assert.Single(last.Items);
        var all = first.Items.Concat(second.Items).Concat(last.Items).ToArray();
        var expected = account.Transactions.OrderByDescending(t => t.CreatedDate)
            .ThenByDescending(t => new System.Data.SqlTypes.SqlGuid(t.Id));
        Assert.Equal(expected.Select(t => t.Id), all.Select(t => t.Id));
        Assert.Empty((await Read(account.Id, "?pageNumber=4")).Items);
        Assert.Equal(10, (await Read(account.Id, "?startDate=2026-01-02T09:00:00Z")).TotalCount);
        Assert.Equal(11, (await Read(account.Id, "?endDate=2026-01-01T05:00:00-04:00")).TotalCount);
        Assert.Equal(11, (await Read(account.Id, "?type=Debit")).TotalCount);
        Assert.Equal(10, (await Read(account.Id, "?type=Credit")).TotalCount);
        const string range = "?startDate=2026-01-01T09:00:00Z&endDate=2026-01-01T09:00:00Z";
        Assert.Equal(11, (await Read(account.Id, range)).TotalCount);
        var combined = await Read(account.Id, range + "&type=Debit");
        Assert.Equal(6, combined.TotalCount);
        Assert.All(combined.Items, item => Assert.Equal(TransactionType.Debit, item.Type));
        Assert.Contains("[CreatedDate] >=", commands[2]);
        Assert.Contains("[CreatedDate] <=", commands[2]);
        Assert.Contains("[Type] =", commands[2]);
        foreach (var command in commands)
            _output.WriteLine(command);
        Assert.Empty((await Read(account.Id, "?endDate=2025-12-31T00:00:00Z")).Items);
        Assert.Empty((await Read(empty.Id)).Items);
        account.IsActive = false;
        await seed.SaveChangesAsync();
        Assert.Equal(21, (await Read(account.Id)).TotalCount);
        seed.Remove(account.Customer);
        await seed.SaveChangesAsync();
        Assert.Equal(21, (await Read(account.Id)).TotalCount);
        seed.Remove(account);
        seed.Remove(empty);
        await seed.SaveChangesAsync();
        Assert.False(await seed.Accounts.AnyAsync(x => x.Id == account.Id));
        Assert.Equal(21, (await Read(account.Id)).TotalCount);
        Assert.Empty((await Read(empty.Id)).Items);
        commands.Clear();
        using var missing = await client.GetAsync($"/api/accounts/{Guid.NewGuid()}/transactions");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Single(commands);
        await transaction.RollbackAsync();
    }
}
