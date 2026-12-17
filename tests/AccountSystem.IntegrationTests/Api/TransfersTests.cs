using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AccountSystem.API.Security;
using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Features.Transfers;
using AccountSystem.Domain.Entities;
using AccountSystem.Domain.Enums;
using AccountSystem.Infrastructure.Persistence;
using AccountSystem.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace AccountSystem.IntegrationTests.Api;

[Collection("Historial SQL")]
public class TransfersTests : IAsyncLifetime
{
    private const string Connection = @"Server=localhost\SQLEXPRESS;Database=AccountSystemTestsDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
    private const string Url = "/api/transfers";
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _otherUser = Guid.NewGuid();
    private readonly DevelopmentJwtTestTokens _tokens = new DevelopmentJwtTestTokens();
    private readonly ConcurrentQueue<string> _commands = new ConcurrentQueue<string>();
    private readonly ITestOutputHelper _output;
    private readonly AccountDbContext _db;
    private bool _seeded;

    public TransfersTests(ITestOutputHelper output)
    {
        _output = output;
        var options = new DbContextOptionsBuilder<AccountDbContext>().UseSqlServer(Connection).Options;
        _db = new AccountDbContext(options, TimeProvider.System, new TestCurrentUser { UserId = _user });
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = _db;
        if (!_seeded)
            return;

        // Solo registros creados por los usuarios únicos de esta prueba en AccountSystemTestsDb.
        await using var cleanup = await db.Database.BeginTransactionAsync();
        await db.Transactions.Where(x => x.CreatedById == _user || x.CreatedById == _otherUser).ExecuteDeleteAsync();
        await db.Transfers.Where(x => x.CreatedById == _user || x.CreatedById == _otherUser).ExecuteDeleteAsync();
        await db.Accounts.IgnoreQueryFilters().Where(x => x.CreatedById == _user).ExecuteDeleteAsync();
        await db.Customers.IgnoreQueryFilters().Where(x => x.CreatedById == _user).ExecuteDeleteAsync();
        await cleanup.CommitAsync();
    }

    private WebApplicationFactory<Program> CreateFactory(params IInterceptor[] interceptors)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.PostConfigure<JwtBearerOptions>(SecurityConfiguration.DevelopmentScheme, _tokens.Configure);
                services.AddScoped(provider =>
                {
                    var options = new DbContextOptionsBuilder<AccountDbContext>().UseSqlServer(Connection)
                        .AddInterceptors(interceptors)
                        .LogTo(_commands.Enqueue, new[] { RelationalEventId.CommandExecuted }).Options;
                    return new AccountDbContext(options, TimeProvider.System, provider.GetRequiredService<ICurrentUser>());
                });
            });
        });
    }

    private void Authenticate(HttpClient client, string role = "Operator", Guid? user = null)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            _tokens.Create(role, (user ?? _user).ToString()));
    }

    private static Account NewAccount(decimal balance = 100m)
    {
        return new Account
        {
            AccountNumber = Guid.NewGuid().ToString("N")[..20],
            Balance = balance,
            Customer = new Customer
            {
                Identification = Guid.NewGuid().ToString("N")[..20],
                FirstName = "Ana",
                LastName = "Rosario"
            }
        };
    }

    private async Task Seed(params Account[] accounts)
    {
        _db.AddRange(accounts);
        await _db.SaveChangesAsync();
        _seeded = true;
        _db.ChangeTracker.Clear();
    }

    private static TransferInput Input(Account source, Account destination, decimal amount = 25m)
    {
        return new TransferInput { SourceAccountId = source.Id, DestinationAccountId = destination.Id, Amount = amount };
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, object input, Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(input) };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task OpenApiDocumentsRequiredIdempotencyHeader()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var post = document.GetProperty("paths").GetProperty(Url).GetProperty("post");
        var header = post.GetProperty("parameters").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == "Idempotency-Key");
        Assert.Equal("header", header.GetProperty("in").GetString());
        Assert.True(header.GetProperty("required").GetBoolean());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("incorrecta")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task RejectsMissingOrInvalidHeader(string? key)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        if (key != null)
            client.DefaultRequestHeaders.Add("Idempotency-Key", key);
        var input = new TransferInput { SourceAccountId = Guid.NewGuid(), DestinationAccountId = Guid.NewGuid(), Amount = 1m };
        using var response = await client.PostAsJsonAsync(Url, input);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("La solicitud contiene errores de validación.", body.GetProperty("title").GetString());
        var error = Assert.Single(body.GetProperty("errors").EnumerateObject());
        Assert.Contains(error.Name, new[] { "Idempotency-Key", "IdempotencyKey" });
        Assert.Empty(_commands);
    }

    [SqlServerFact]
    public Task RejectsDifferentRepeatedKeys() => CheckMultipleKeys(false, false);

    [SqlServerFact]
    public Task RejectsIdenticalRepeatedKeys() => CheckMultipleKeys(true, false);

    [SqlServerFact]
    public Task RejectsCommaSeparatedKeys() => CheckMultipleKeys(false, true);

    private async Task CheckMultipleKeys(bool identical, bool commaSeparated)
    {
        var source = NewAccount();
        var destination = NewAccount();
        await Seed(source, destination);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        var first = Guid.NewGuid().ToString();
        var second = identical ? first : Guid.NewGuid().ToString();
        using var request = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = JsonContent.Create(Input(source, destination))
        };
        if (commaSeparated)
            request.Headers.Add("Idempotency-Key", $"{first},{second}");
        else
            request.Headers.Add("Idempotency-Key", new[] { first, second });

        using var response = await client.SendAsync(request);
        _output.WriteLine($"HTTP {(int)response.StatusCode}, transferencias: {await _db.Transfers.CountAsync(x => x.CreatedById == _user)}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertUnchanged(source, destination);
        Assert.Empty(_commands);
    }

    [Theory]
    [InlineData(null, 401)]
    [InlineData("Guest", 403)]
    [InlineData("Operator", 400)]
    public async Task RejectsUnauthorizedOrInvalidRequests(string? role, int status)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        if (role != null)
            Authenticate(client, role);
        using var response = await PostAsync(client, new TransferInput());
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Empty(_commands);
    }

    [SqlServerFact]
    public async Task IgnoresUnknownFieldsAndPreservesServerManagedValues()
    {
        var source = NewAccount(100m);
        var destination = NewAccount(20m);
        await Seed(source, destination);
        var suppliedId = Guid.NewGuid();
        var suppliedDate = DateTimeOffset.UnixEpoch;
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        using var response = await PostAsync(client, new
        {
            SourceAccountId = source.Id, DestinationAccountId = destination.Id, Amount = 10m,
            Id = suppliedId, TransferId = suppliedId, IdempotencyKey = suppliedId,
            Balance = 1m, BalanceAfter = 1m, SourceBalanceAfter = 1m, DestinationBalanceAfter = 1m,
            CreatedById = suppliedId, CreatedDate = suppliedDate,
            LastUpdatedById = suppliedId, LastUpdatedDate = suppliedDate,
            Transactions = new[] { new { Id = suppliedId, AccountId = suppliedId, BalanceAfter = 1m } }
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<TransferDto>();
        Assert.NotNull(dto);
        Assert.Equal(90m, dto.SourceBalanceAfter);
        Assert.Equal(30m, dto.DestinationBalanceAfter);

        var transfer = await _db.Transfers.Include(x => x.Transactions).SingleAsync(x => x.Id == dto.Id);
        Assert.NotEqual(suppliedId, transfer.Id);
        Assert.NotEqual(suppliedId, transfer.IdempotencyKey);
        Assert.Equal(source.Id, transfer.SourceAccountId);
        Assert.Equal(destination.Id, transfer.DestinationAccountId);
        Assert.Equal(_user, transfer.CreatedById);
        Assert.NotEqual(suppliedDate, transfer.CreatedDate);
        Assert.Equal(2, transfer.Transactions.Count);
        foreach (var original in new[] { source, destination })
        {
            var account = await _db.Accounts.SingleAsync(x => x.Id == original.Id);
            Assert.Equal(original == source ? 90m : 30m, account.Balance);
            Assert.Equal(original.CreatedDate, account.CreatedDate);
            Assert.Equal(_user, account.CreatedById);
            Assert.Equal(_user, account.LastUpdatedById);
            Assert.Equal(transfer.CreatedDate, account.LastUpdatedDate);
            var movement = transfer.Transactions.Single(x => x.AccountId == account.Id);
            Assert.NotEqual(suppliedId, movement.Id);
            Assert.Equal(transfer.Id, movement.TransferId);
            Assert.Equal(account.Balance, movement.BalanceAfter);
            Assert.Equal(_user, movement.CreatedById);
            Assert.Equal(transfer.CreatedDate, movement.CreatedDate);
        }
    }

    [SqlServerFact]
    public async Task CommitsBothBalancesAndExactlyOneAuditedPair()
    {
        var source = NewAccount();
        var destination = NewAccount(0);
        await Seed(source, destination);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client, "Administrator");
        var key = Guid.NewGuid();
        using var response = await PostAsync(client, Input(source, destination, 100m), key);
        _output.WriteLine(await response.Content.ReadAsStringAsync());
        foreach (var sql in _commands)
            _output.WriteLine(sql);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await response.Content.ReadFromJsonAsync<TransferDto>();
        Assert.NotNull(dto);
        var transfer = await _db.Transfers.Include(x => x.Transactions).SingleAsync(x => x.CreatedById == _user);
        Assert.NotEqual(Guid.Empty, transfer.Id);
        Assert.NotEqual(Guid.Empty, transfer.IdempotencyKey);
        Assert.Equal(key, transfer.IdempotencyKey);
        Assert.Equal(transfer.Id, dto.Id);
        Assert.Equal(source.Id, dto.SourceAccountId);
        Assert.Equal(destination.Id, dto.DestinationAccountId);
        Assert.Equal(100m, dto.Amount);
        Assert.Null(dto.Description);
        Assert.Equal(transfer.CreatedDate, dto.Date);
        Assert.NotEqual(default, dto.Date);
        Assert.Equal(0m, dto.SourceBalanceAfter);
        Assert.Equal(100m, dto.DestinationBalanceAfter);
        Assert.Equal(2, transfer.Transactions.Count);
        Assert.All(transfer.Transactions, t =>
        {
            Assert.NotEqual(Guid.Empty, t.Id);
            Assert.Equal(transfer.Id, t.TransferId);
            Assert.Equal(_user, t.CreatedById);
            Assert.Equal(dto.Date, t.CreatedDate);
            Assert.Equal(100m, t.Amount);
        });
        var debit = transfer.Transactions.Single(x => x.Type == TransactionType.Debit);
        var credit = transfer.Transactions.Single(x => x.Type == TransactionType.Credit);
        Assert.Equal(source.Id, debit.AccountId);
        Assert.Equal(destination.Id, credit.AccountId);
        Assert.Equal("Transferencia enviada", debit.Description);
        Assert.Equal("Transferencia recibida", credit.Description);
        Assert.Equal(0m, debit.BalanceAfter);
        Assert.Equal(100m, credit.BalanceAfter);
        var balances = await _db.Accounts.Where(x => x.CreatedById == _user).ToListAsync();
        Assert.Equal(2, balances.Count);
        Assert.Equal(100m, balances.Sum(x => x.Balance));
        Assert.All(balances, x =>
        {
            Assert.Equal(_user, x.LastUpdatedById);
            Assert.Equal(dto.Date, x.LastUpdatedDate);
            Assert.Equal(x.Id == source.Id ? 0m : 100m, x.Balance);
            Assert.NotEqual(x.Id == source.Id ? source.RowVersion : destination.RowVersion, x.RowVersion);
        });
        Assert.Contains(_commands, sql => sql.Contains("AND [RowVersion] ="));
    }

    [SqlServerFact]
    public async Task TransfersBetweenAccountsOfTheSameCustomer()
    {
        var source = NewAccount();
        var destination = NewAccount(0m);
        destination.Customer = source.Customer;
        await Seed(source, destination);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        using var response = await PostAsync(client, Input(source, destination));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(source.CustomerId, destination.CustomerId);
        await AssertSingleTransfer(source, destination, 25m);
    }

    [SqlServerFact]
    public async Task AllowsExactMaximumDestinationBalance()
    {
        var source = NewAccount(0.01m);
        var destination = NewAccount(9999999999999999.98m);
        await Seed(source, destination);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        using var response = await PostAsync(client, Input(source, destination, 0.01m));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertSingleTransfer(source, destination, 0.01m);
    }

    private async Task AssertSingleTransfer(Account source, Account destination, decimal amount)
    {
        var transfer = await _db.Transfers.Include(x => x.Transactions).SingleAsync(x => x.CreatedById == _user);
        Assert.Equal(amount, transfer.Amount);
        Assert.Equal(2, transfer.Transactions.Count);
        var debit = transfer.Transactions.Single(x => x.Type == TransactionType.Debit);
        var credit = transfer.Transactions.Single(x => x.Type == TransactionType.Credit);
        Assert.Equal(source.Id, debit.AccountId);
        Assert.Equal(destination.Id, credit.AccountId);
        Assert.All(transfer.Transactions, x => Assert.Equal(amount, x.Amount));
        Assert.Equal(source.Balance - amount, debit.BalanceAfter);
        Assert.Equal(destination.Balance + amount, credit.BalanceAfter);
        var accounts = await _db.Accounts.Where(x => x.CreatedById == _user).ToListAsync();
        Assert.Equal(debit.BalanceAfter, accounts.Single(x => x.Id == source.Id).Balance);
        Assert.Equal(credit.BalanceAfter, accounts.Single(x => x.Id == destination.Id).Balance);
    }

    [SqlServerFact]
    public async Task RejectsUnavailableAccountsCustomersAndInvalidBalancesWithoutWrites()
    {
        var active = NewAccount();
        var inactive = NewAccount();
        inactive.IsActive = false;
        var deleted = NewAccount(0);
        deleted.IsDelete = true;
        var inactiveCustomer = NewAccount();
        inactiveCustomer.Customer.IsActive = false;
        var deletedCustomer = NewAccount();
        deletedCustomer.Customer.IsDelete = true;
        var full = NewAccount(9999999999999999.99m);
        var missing = new Account { Id = Guid.NewGuid() };
        var accounts = new[] { active, inactive, deleted, inactiveCustomer, deletedCustomer, full };
        await Seed(accounts);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        foreach (var account in new[] { missing, deleted, inactive, inactiveCustomer, deletedCustomer })
        {
            var expected = account == missing || account == deleted ? 404 : 422;
            foreach (var input in new[] { Input(account, active), Input(active, account) })
            {
                using var response = await PostAsync(client, input);
                Assert.Equal(expected, (int)response.StatusCode);
                var detail = expected == 404
                    ? input.SourceAccountId == account.Id
                        ? "La cuenta de origen no existe."
                        : "La cuenta de destino no existe."
                    : account == inactive
                        ? "Ambas cuentas deben estar activas."
                        : "Los titulares de ambas cuentas deben estar disponibles para operar.";
                Assert.Equal(detail, (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Detail);
            }
        }
        foreach (var amount in new[] { 101m, 1m })
        {
            using var response = await PostAsync(client, Input(active, full, amount));
            Assert.Equal(422, (int)response.StatusCode);
            var detail = amount > 100 ? "La cuenta de origen no tiene fondos suficientes."
                : "El balance de destino superaría el máximo permitido.";
            Assert.Equal(detail, (await response.Content.ReadFromJsonAsync<ProblemDetails>())?.Detail);
        }
        await AssertUnchanged(accounts);
    }

    private async Task AssertUnchanged(params Account[] accounts)
    {
        var saved = await _db.Accounts.IgnoreQueryFilters().Where(x => x.CreatedById == _user).ToListAsync();
        foreach (var original in accounts)
        {
            var account = saved.Single(x => x.Id == original.Id);
            Assert.Equal(original.Balance, account.Balance);
            Assert.Equal(original.RowVersion, account.RowVersion);
        }
        Assert.False(await _db.Transactions.AnyAsync(x => x.CreatedById == _user));
        Assert.False(await _db.Transfers.AnyAsync(x => x.CreatedById == _user));
    }

    private class InvalidMovement : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            // Fuerza CK_Transactions_Amount en SQL Server después de validar la solicitud.
            var credit = eventData.Context!.ChangeTracker.Entries<Transaction>()
                .Single(x => x.Entity.Type == TransactionType.Credit);
            credit.Entity.Amount = 0m;
            return ValueTask.FromResult(result);
        }
    }

    [SqlServerFact]
    public async Task DatabaseConstraintFailureLeavesNoPartialTransfer()
    {
        var source = NewAccount();
        var destination = NewAccount();
        await Seed(source, destination);
        using var factory = CreateFactory(new InvalidMovement());
        using var client = factory.CreateClient();
        Authenticate(client);
        using var response = await PostAsync(client, Input(source, destination));
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("CK_Transactions_Amount", await response.Content.ReadAsStringAsync());
        await AssertUnchanged(source, destination);
    }

    private class FailAfterSave : SaveChangesInterceptor
    {
        public int Written { get; private set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            Written = result;
            throw new InvalidOperationException("Fallo de prueba tras escribir.");
        }
    }

    [SqlServerFact]
    public async Task RollsBackAllFiveWritesOnFailureBeforeCommit()
    {
        var source = NewAccount();
        var destination = NewAccount();
        await Seed(source, destination);
        var failure = new FailAfterSave();
        using var factory = CreateFactory(failure);
        using var client = factory.CreateClient();
        Authenticate(client);
        var key = Guid.NewGuid();
        using var response = await PostAsync(client, Input(source, destination), key);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("Fallo de prueba", await response.Content.ReadAsStringAsync());
        Assert.Equal(5, failure.Written);
        await AssertUnchanged(source, destination);

        using var healthyFactory = CreateFactory();
        using var retryClient = healthyFactory.CreateClient();
        Authenticate(retryClient);
        using var retry = await PostAsync(retryClient, Input(source, destination), key);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(1, await _db.Transfers.CountAsync(x => x.CreatedById == _user && x.IdempotencyKey == key));
        Assert.Equal(2, await _db.Transactions.CountAsync(x => x.CreatedById == _user));
    }

    [SqlServerFact]
    public async Task ReplaysOriginalBalancesAfterFurtherTransfersAndAccountClosure()
    {
        var a = NewAccount();
        var b = NewAccount();
        await Seed(a, b);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        var key = Guid.NewGuid();
        var input = Input(a, b);
        using var first = await PostAsync(client, input, key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var original = await first.Content.ReadFromJsonAsync<TransferDto>();
        Assert.NotNull(original);
        Assert.Equal(75m, original.SourceBalanceAfter);
        Assert.Equal(125m, original.DestinationBalanceAfter);
        _output.WriteLine(await first.Content.ReadAsStringAsync());

        foreach (var description in new[] { "", "   ", null })
        {
            input.Description = description;
            _commands.Clear();
            using var replay = await PostAsync(client, input, key);
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equivalent(original, await replay.Content.ReadFromJsonAsync<TransferDto>(), true);
            Assert.Single(_commands);
        }
        _output.WriteLine(_commands.Single());
        Assert.Equal(1, await _db.Transfers.CountAsync(x => x.CreatedById == _user));
        Assert.Equal(2, await _db.Transactions.CountAsync(x => x.CreatedById == _user));
        using var second = await PostAsync(client, Input(a, b, 75));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var source = await _db.Accounts.Include(x => x.Customer).SingleAsync(x => x.Id == a.Id);
        Assert.Equal(0m, source.Balance);
        Assert.Equal(200m, await _db.Accounts.Where(x => x.Id == b.Id).Select(x => x.Balance).SingleAsync());
        source.IsActive = false;
        await _db.SaveChangesAsync();
        using var inactive = await PostAsync(client, input, key);
        Assert.Equal(HttpStatusCode.OK, inactive.StatusCode);
        Assert.Equivalent(original, await inactive.Content.ReadFromJsonAsync<TransferDto>(), true);
        _db.Remove(source);
        _db.Remove(source.Customer);
        await _db.SaveChangesAsync();
        using var closed = await PostAsync(client, input, key);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equivalent(original, await closed.Content.ReadFromJsonAsync<TransferDto>(), true);
        Assert.Equal(2, await _db.Transfers.CountAsync(x => x.CreatedById == _user));
        Assert.Equal(4, await _db.Transactions.CountAsync(x => x.CreatedById == _user));
    }

    [SqlServerFact]
    public async Task RejectsChangesToAnyOriginalFieldBeforeCheckingAccounts()
    {
        var a = NewAccount();
        var b = NewAccount();
        await Seed(a, b);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client);
        var key = Guid.NewGuid();
        var input = Input(a, b);
        input.Description = "Pago";
        using var first = await PostAsync(client, input, key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var missing = new Account { Id = Guid.NewGuid() };
        var changes = new[] { Input(a, b, 26), Input(missing, b), Input(a, missing), Input(a, b), Input(a, b) };
        foreach (var changed in changes)
            changed.Description = "Pago";
        changes[3].Description = "pago";
        changes[4].Description = "Pago ";
        foreach (var changed in changes)
        {
            using var conflict = await PostAsync(client, changed, key);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            Assert.Contains("datos diferentes", await conflict.Content.ReadAsStringAsync());
        }
        Assert.Equal(1, await _db.Transfers.CountAsync(x => x.CreatedById == _user));
        Assert.Equal(2, await _db.Transactions.CountAsync(x => x.CreatedById == _user));
    }

    [SqlServerFact]
    public async Task SameKeyIsIndependentForDifferentUsers()
    {
        var a = NewAccount();
        var b = NewAccount();
        await Seed(a, b);
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var key = Guid.NewGuid();
        var input = Input(a, b);
        foreach (var user in new[] { _user, _otherUser, _user, _otherUser })
        {
            Authenticate(client, user: user);
            using var response = await PostAsync(client, input, key);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = await response.Content.ReadFromJsonAsync<TransferDto>();
            Assert.NotNull(result);
            var saved = await _db.Transfers.SingleAsync(x => x.CreatedById == user && x.IdempotencyKey == key);
            Assert.Equal(saved.Id, result.Id);
            Assert.Equal(user == _user ? 75m : 50m, result.SourceBalanceAfter);
        }
        Assert.Equal(2, await _db.Transfers.CountAsync(x => x.IdempotencyKey == key));
        Assert.Equal(4, await _db.Transactions.CountAsync(x => x.AccountId == a.Id || x.AccountId == b.Id));
    }

    [SqlServerFact]
    public async Task OtherUniqueIndexesAreNotIdempotencyConflicts()
    {
        var a = NewAccount();
        await Seed(a);
        var duplicate = NewAccount();
        duplicate.AccountNumber = a.AccountNumber;
        _db.Add(duplicate);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
        Assert.Contains("UX_Accounts_AccountNumber", error.InnerException!.Message);
        using var factory = CreateFactory();
        var detector = factory.Services.GetRequiredService<ITransferConflictDetector>();
        Assert.False(detector.IsConflict(error));
        Assert.True(detector.IsConflict(new DbUpdateConcurrencyException()));
    }

    [SqlServerFact]
    public Task ConcurrentIdenticalRequestsReturnTheSameTransfer() => RaceWithSameKey(true, true);

    [SqlServerFact]
    public Task ConcurrentDifferentRequestsHitUniqueIndexAndReturnConflict() => RaceWithSameKey(false, false);

    [SqlServerFact]
    public Task ConcurrentDifferentAmountsReturnKeyConflictAfterRowVersionConflict() => RaceWithSameKey(true, false);

    private async Task RaceWithSameKey(bool sameAccounts, bool identical)
    {
        var a = NewAccount();
        var b = NewAccount();
        var c = NewAccount();
        var d = NewAccount();
        await Seed(a, b, c, d);
        var gate = new ConcurrentSaves();
        using var factory = CreateFactory(gate);
        using var client = factory.CreateClient();
        Authenticate(client);
        var key = Guid.NewGuid();
        // Cuentas disjuntas fuerzan la colisión del índice sin compartir RowVersion.
        var second = sameAccounts ? Input(a, b, identical ? 25m : 30m) : Input(c, d);
        var responses = await Task.WhenAll(PostAsync(client, Input(a, b), key), PostAsync(client, second, key));
        using var one = responses[0];
        using var two = responses[1];
        Assert.Equal(2, gate.Connections.Values.Distinct().Count());
        _output.WriteLine($"HTTP {(int)one.StatusCode} / {(int)two.StatusCode}");
        if (identical)
        {
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            var original = await one.Content.ReadFromJsonAsync<TransferDto>();
            Assert.NotNull(original);
            Assert.Equivalent(original, await two.Content.ReadFromJsonAsync<TransferDto>(), true);
        }
        else
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var conflict = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
            Assert.Contains("datos diferentes", await conflict.Content.ReadAsStringAsync());
        }
        var saved = await _db.Transfers.SingleAsync(x => x.CreatedById == _user);
        Assert.Equal(key, saved.IdempotencyKey);
        var movements = await _db.Transactions.Where(x => x.CreatedById == _user).ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.All(movements, x => Assert.Equal(saved.Id, x.TransferId));
        var balances = await _db.Accounts.Where(x => x.CreatedById == _user).ToListAsync();
        Assert.Equal(4, balances.Count);
        foreach (var account in balances)
            Assert.Equal(account.Id == saved.SourceAccountId ? 100m - saved.Amount :
                account.Id == saved.DestinationAccountId ? 100m + saved.Amount : 100m, account.Balance);
    }

    // Espera a que las dos solicitudes lean la misma versión antes de permitir las escrituras.
    [SqlServerFact]
    public async Task RecoversConfirmedTransferAfterConcurrentDebitExhaustsFunds()
    {
        var source = NewAccount();
        var destination = NewAccount(0m);
        await Seed(source, destination);
        var input = Input(source, destination, 100m);
        var key = Guid.NewGuid();
        var pause = new PauseBeforeAccountRead();
        using var firstFactory = CreateFactory(pause);
        using var secondFactory = CreateFactory();
        using var first = firstFactory.CreateClient();
        using var second = secondFactory.CreateClient();
        Authenticate(first);
        Authenticate(second);

        // La primera solicitud ya buscó la clave, pero aún no ha leído los balances.
        var pending = PostAsync(first, input, key);
        TransferDto? confirmed;
        try
        {
            await pause.Started.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Contains("FROM [Transfers]", Assert.Single(_commands));
            using var response = await PostAsync(second, input, key);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            confirmed = await response.Content.ReadFromJsonAsync<TransferDto>();
            Assert.NotNull(confirmed);
            Assert.Equal(0m, confirmed.SourceBalanceAfter);
            _commands.Clear();
        }
        finally
        {
            pause.Resume.TrySetResult();
        }

        using var recovered = await pending;
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.Equivalent(confirmed, await recovered.Content.ReadFromJsonAsync<TransferDto>(), strict: true);
        Assert.Equal(1, pause.Rollbacks);
        Assert.Collection(_commands,
            sql => Assert.Contains("FROM [Accounts]", sql),
            sql => Assert.Contains("FROM [Customers]", sql),
            sql => Assert.Contains("FROM [Transfers]", sql));
        await AssertSingleTransfer(source, destination, 100m);
    }

    private class PauseBeforeAccountRead : DbTransactionInterceptor
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Rollbacks { get; private set; }

        public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
            TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await Resume.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            return result;
        }

        public override Task TransactionRolledBackAsync(DbTransaction transaction,
            TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Rollbacks++;
            return Task.CompletedTask;
        }
    }

    private class ConcurrentSaves : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentDictionary<Guid, Guid> Connections { get; } = new ConcurrentDictionary<Guid, Guid>();

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            var connection = (Microsoft.Data.SqlClient.SqlConnection)db.Database.GetDbConnection();
            Connections.TryAdd(db.ContextId.InstanceId, connection.ClientConnectionId);
            if (Connections.Count == 2)
                _ready.TrySetResult();
            await _ready.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            return result;
        }
    }

    [SqlServerFact]
    public Task ConcurrentDebits() => Race(true, false);

    [SqlServerFact]
    public Task ConcurrentCredits() => Race(false, true);

    [SqlServerFact]
    public Task OppositeDirections() => Race(false, false);

    private async Task Race(bool sameSource, bool sameDestination)
    {
        var a = NewAccount();
        var b = NewAccount();
        var c = NewAccount();
        await Seed(a, b, c);
        var gate = new ConcurrentSaves();
        using var factory = CreateFactory(gate);
        using var client = factory.CreateClient();
        Authenticate(client);
        var first = Input(a, b, 75);
        var second = sameSource ? Input(a, c, 80) : sameDestination ? Input(c, b, 80) : Input(b, a, 80);
        first.Description = "Primera";
        second.Description = "Segunda";
        var responses = await Task.WhenAll(PostAsync(client, first), PostAsync(client, second));
        using var one = responses[0];
        using var two = responses[1];
        _output.WriteLine($"HTTP {(int)one.StatusCode} / {(int)two.StatusCode}");
        Assert.Equal(2, gate.Connections.Values.Distinct().Count());
        var success = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        var conflict = Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("Conflicto de concurrencia", await conflict.Content.ReadAsStringAsync());
        var winner = success == one ? first : second;
        var transfer = await _db.Transfers.SingleAsync(x => x.CreatedById == _user);
        var movements = await _db.Transactions.Where(x => x.CreatedById == _user).ToListAsync();
        Assert.Equal(winner.Description, transfer.Description);
        Assert.Equal(winner.Amount, transfer.Amount);
        Assert.Equal(2, movements.Count);
        Assert.All(movements, movement =>
        {
            Assert.Equal(transfer.Id, movement.TransferId);
            Assert.Equal(winner.Description, movement.Description);
            Assert.Equal(winner.Amount, movement.Amount);
        });
        var balances = await _db.Accounts.Where(x => x.CreatedById == _user).ToListAsync();
        Assert.Equal(300m, balances.Sum(x => x.Balance));
        foreach (var account in balances)
        {
            var debit = account.Id == winner.SourceAccountId;
            var credit = account.Id == winner.DestinationAccountId;
            var expected = 100m + (debit ? -winner.Amount : credit ? winner.Amount : 0m);
            Assert.Equal(expected, account.Balance);
            if (debit || credit)
            {
                var movement = movements.Single(x => x.AccountId == account.Id);
                Assert.Equal(debit ? TransactionType.Debit : TransactionType.Credit, movement.Type);
                Assert.Equal(expected, movement.BalanceAfter);
            }
        }
    }
}
