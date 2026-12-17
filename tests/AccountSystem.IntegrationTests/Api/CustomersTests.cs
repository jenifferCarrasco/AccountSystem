using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AccountSystem.API.Security;
using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Application.Features.Customers;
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

[Collection("Historial SQL")]
public class CustomersTests
{
    private readonly DevelopmentJwtTestTokens _tokens = new DevelopmentJwtTestTokens();
    private readonly ITestOutputHelper _output;

    public CustomersTests(ITestOutputHelper output)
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

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("Guest", HttpStatusCode.Forbidden)]
    public async Task RejectsUnauthorizedRequests(string? role, HttpStatusCode status)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        if (role != null)
            Authenticate(client, role);
        using var response = await client.GetAsync("/api/customers");
        Assert.Equal(status, response.StatusCode);
    }

    [Theory]
    [InlineData("pageNumber=0")]
    [InlineData("pageSize=101")]
    [InlineData("pageNumber=2147483647&pageSize=2")]
    [InlineData("identification=123456789012345678901")]
    [InlineData("isActive=invalid")]
    public async Task RejectsInvalidParameters(string parameters)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        Authenticate(client, "Operator");
        using var response = await client.GetAsync("/api/customers?" + parameters);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEmpty(body.GetProperty("errors").EnumerateObject());
    }

    [SqlServerFact]
    public async Task ReturnsOrderedPagesAndFilteredCustomersWithTwoSqlCommands()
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
        var customers = Enumerable.Range(1, 13).Select(n => new Customer
        {
            Identification = $"CLI-{n:D12}",
            FirstName = n == 1 ? "Ana" : "Luis",
            LastName = n <= 2 ? "Santos" : "Vega",
            IsActive = n != 2,
            IsDelete = n == 13
        }).ToList();
        await using (var db = new AccountDbContext(options, TimeProvider.System, new TestCurrentUser()))
        {
            await db.Database.UseTransactionAsync(transaction);
            db.AddRange(customers);
            await db.SaveChangesAsync();
        }

        Authenticate(client, "Administrator");
        commands.Clear();
        var first = await client.GetFromJsonAsync<JsonElement>("/api/customers");
        var items = first.GetProperty("items");
        Assert.Equal(1, first.GetProperty("pageNumber").GetInt32());
        Assert.Equal(10, first.GetProperty("pageSize").GetInt32());
        Assert.Equal(12, first.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, first.GetProperty("totalPages").GetInt32());
        Assert.Equal(10, items.GetArrayLength());
        Assert.Equal(new[] { "firstName", "id", "identification", "isActive", "lastName" },
            items[0].EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal(2, commands.Count);
        Assert.Contains("COUNT_BIG", commands[0]);
        Assert.Contains("ORDER BY [c].[FirstName], [c].[LastName], [c].[Id]", commands[1]);
        Assert.Contains("OFFSET", commands[1]);
        Assert.Contains("FETCH NEXT", commands[1]);
        Assert.DoesNotContain("CreatedById", commands[1]);
        Assert.DoesNotContain("LastUpdated", commands[1]);

        Authenticate(client, "Operator");
        async Task<Page<CustomerDto>> Read(string filters)
        {
            commands.Clear();
            var page = await client.GetFromJsonAsync<Page<CustomerDto>>("/api/customers?" + filters);
            Assert.NotNull(page);
            Assert.Equal(2, commands.Count);
            return page;
        }

        var second = await Read("pageNumber=2");
        Assert.Equal(2, second.Items.Count);
        var ids = items.EnumerateArray().Select(x => x.GetProperty("id").GetGuid())
            .Concat(second.Items.Select(x => x.Id));
        var expected = customers.Where(x => !x.IsDelete).OrderBy(x => x.FirstName)
            .ThenBy(x => x.LastName).ThenBy(x => new System.Data.SqlTypes.SqlGuid(x.Id));
        Assert.Equal(expected.Select(x => x.Id), ids);
        Assert.Empty((await Read("pageNumber=3")).Items);
        Assert.Equal(12, (await Read("identification=")).TotalCount);
        Assert.Equal(12, (await Read("identification=%20%20")).TotalCount);
        Assert.Empty((await Read("identification=CLI-00000000000")).Items);
        Assert.Empty((await Read("identification=CLI-000000000013")).Items);
        Assert.Empty((await Read("identification=INEXISTENTE")).Items);
        var active = await Read("isActive=true&pageSize=100");
        Assert.Equal(11, active.TotalCount);
        Assert.All(active.Items, item => Assert.True(item.IsActive));
        Assert.Equal(customers[1].Id, Assert.Single((await Read("isActive=false")).Items).Id);
        Assert.Empty((await Read("identification=CLI-000000000002&isActive=true")).Items);
        Assert.Empty((await Read("identification=CLI-000000000013&isActive=false")).Items);
        var combined = await Read("identification=%20CLI-000000000002%20&isActive=false");
        Assert.Equal(customers[1].Id, Assert.Single(combined.Items).Id);
        Assert.All(commands, sql => Assert.Contains("[IsActive] =", sql));
        var match = await Read("identification=%20CLI-000000000002%20");
        Assert.Equal(1, match.TotalCount);
        var customer = Assert.Single(match.Items);
        Assert.Equal(customers[1].Identification, customer.Identification);
        Assert.Equal(customers[1].Id, customer.Id);
        Assert.Equal("Luis", customer.FirstName);
        Assert.Equal("Santos", customer.LastName);
        Assert.False(customer.IsActive);
        Assert.All(commands, sql => Assert.Contains("[Identification] =", sql));
        foreach (var command in commands)
            _output.WriteLine(command);
        await transaction.RollbackAsync();
    }
}
