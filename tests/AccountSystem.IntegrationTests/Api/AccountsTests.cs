using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AccountSystem.API.Security;
using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Application.Features.Accounts;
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

public class AccountsTests
{
    private readonly DevelopmentJwtTestTokens _tokens = new DevelopmentJwtTestTokens();
    private readonly ITestOutputHelper _output;

    public AccountsTests(ITestOutputHelper output)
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

    [Fact]
    public async Task DocumentsDefaultSuccessAndGlobalAuthorizationResponses()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var operation = document.GetProperty("paths").GetProperty("/api/accounts").GetProperty("get");
        Assert.Equal(new[] { "AccountNumber", "CustomerIdentification", "IsActive", "PageNumber", "PageSize" },
            operation.GetProperty("parameters").EnumerateArray()
                .Select(parameter => parameter.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
        var responses = operation.GetProperty("responses");
        Assert.Equal(new[] { "200", "401", "403" },
            responses.EnumerateObject().Select(response => response.Name).Order());
        Assert.False(responses.GetProperty("200").TryGetProperty("content", out _));
    }

    [Fact]
    public async Task ReturnsInternalServerErrorWhenAccountRepositoryFails()
    {
        using var factory = CreateFactory(services =>
            services.AddScoped<IRepositoryAsync<Account>>(_ => throw new InvalidOperationException("Dato privado")));
        using var client = factory.CreateClient();
        Authenticate(client, "Operator");
        using var response = await client.GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("Dato privado", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("Guest", HttpStatusCode.Forbidden)]
    public async Task RejectsUnauthorizedRequests(string? role, HttpStatusCode status)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        if (role != null)
            Authenticate(client, role);
        using var response = await client.GetAsync("/api/accounts");
        Assert.Equal(status, response.StatusCode);
    }

    [Theory]
    [InlineData("pageNumber=0")]
    [InlineData("pageSize=101")]
    [InlineData("pageNumber=2147483647&pageSize=2")]
    [InlineData("isActive=invalid")]
    [InlineData("customerIdentification=123456789012345678901")]
    [InlineData("accountNumber=123456789012345678901")]
    public async Task RejectsInvalidParameters(string parameters)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client, "Operator");
        using var response = await client.GetAsync("/api/accounts?" + parameters);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEmpty(body.GetProperty("errors").EnumerateObject());
    }

    [SqlServerFact]
    public async Task ReturnsOrderedPagesAndFilteredAccountsWithTwoSqlCommands()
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
        await using (var db = new AccountDbContext(options, TimeProvider.System, new TestCurrentUser()))
        {
            await db.Database.UseTransactionAsync(transaction);
            var customer = new Customer { Identification = "CLI-01", FirstName = "Lucía", LastName = "Vega" };
            for (var n = 23; n >= 1; n--)
            {
                db.Add(new Account
                {
                    AccountNumber = n.ToString("D4"),
                    Customer = n <= 2 ? customer : new Customer { Identification = $"CLI-{n:D2}", FirstName = "Luis", LastName = "Santos" },
                    Balance = n <= 21 ? n * 10.25m : 0m,
                    IsActive = n != 2 && n != 22,
                    IsDelete = n == 22
                });
            }
            db.Accounts.Local.Single(x => x.AccountNumber == "0023").Customer.IsDelete = true;
            await db.SaveChangesAsync();
        }

        Authenticate(client, "Administrator");
        commands.Clear();
        var first = await client.GetFromJsonAsync<JsonElement>("/api/accounts");
        Assert.Equal(1, first.GetProperty("pageNumber").GetInt32());
        Assert.Equal(10, first.GetProperty("pageSize").GetInt32());
        Assert.Equal(21, first.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, first.GetProperty("totalPages").GetInt32());
        var items = first.GetProperty("items");
        Assert.Equal(10, items.GetArrayLength());
        Assert.Equal("0001", items[0].GetProperty("accountNumber").GetString());
        Assert.Equal("Lucía Vega", items[0].GetProperty("customerName").GetString());
        Assert.Equal(10.25m, items[0].GetProperty("balance").GetDecimal());
        Assert.Equal(new[] { "accountNumber", "balance", "customerId", "customerName", "id", "isActive" },
            items[0].EnumerateObject().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(2, commands.Count);
        Assert.Contains("COUNT_BIG", commands[0]);
        Assert.Contains("OFFSET", commands[1]);
        Assert.Contains("FETCH NEXT", commands[1]);
        Assert.Contains("ORDER BY [a].[AccountNumber]", commands[1]);
        Assert.DoesNotContain("RowVersion", commands[1]);

        Authenticate(client, "Operator");
        async Task<Page<AccountDto>> Read(string filters)
        {
            commands.Clear();
            var page = await client.GetFromJsonAsync<Page<AccountDto>>("/api/accounts?" + filters);
            Assert.NotNull(page);
            Assert.Equal(2, commands.Count);
            return page;
        }

        var customerId = items[0].GetProperty("customerId").GetGuid();
        var customerAccounts = await Read("customerIdentification=CLI-01");
        Assert.Equal(2, customerAccounts.TotalCount);
        Assert.All(customerAccounts.Items, account => Assert.Equal(customerId, account.CustomerId));
        Assert.All(commands, sql => Assert.Contains("[Identification] =", sql));
        Assert.Empty((await Read("customerIdentification=CLI-0")).Items);
        Assert.Empty((await Read("customerIdentification=CLI-23")).Items);
        var hidden = await Read("customerIdentification=CLI-22");
        Assert.Empty(hidden.Items);
        Assert.Equal(0, hidden.TotalCount);
        var second = await Read("pageNumber=2");
        Assert.Equal("0011", second.Items.First().AccountNumber);
        Assert.Equal("0020", second.Items.Last().AccountNumber);
        Assert.Equal("0021", Assert.Single((await Read("pageNumber=3")).Items).AccountNumber);
        var beyond = await Read("pageNumber=4");
        Assert.Empty(beyond.Items);
        Assert.Equal(21, beyond.TotalCount);
        var partial = await Read("accountNumber=001");
        Assert.Equal(11, partial.TotalCount);
        Assert.Equal("0001", partial.Items.First().AccountNumber);
        Assert.Equal(2, (await Read("customerIdentification=%20CLI-01%20")).TotalCount);
        Assert.Equal(21, (await Read("customerIdentification=")).TotalCount);
        Assert.Equal(21, (await Read("accountNumber=&customerIdentification=%20%20")).TotalCount);
        Assert.Equal(20, (await Read("isActive=true")).TotalCount);
        Assert.Equal("0002", Assert.Single((await Read("isActive=false")).Items).AccountNumber);
        var empty = await Read("customerIdentification=Inexistente");
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalPages);
        var combined = await Read("customerIdentification=%20CLI-01%20&accountNumber=%20000%20&isActive=false&pageSize=1");
        Assert.Equal("0002", Assert.Single(combined.Items).AccountNumber);
        Assert.Contains("WHERE", commands[1]);
        Assert.True(commands[1].LastIndexOf("WHERE", StringComparison.Ordinal) < commands[1].IndexOf("OFFSET", StringComparison.Ordinal));
        foreach (var command in commands)
            _output.WriteLine(command);
        await transaction.RollbackAsync();
    }
}
