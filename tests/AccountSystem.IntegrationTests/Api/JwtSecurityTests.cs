using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AccountSystem.API.Security;
using AccountSystem.Application.Abstractions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AccountSystem.IntegrationTests.Api;

[ApiController]
[Route("tests/current-user")]
[Authorize(Policy = SecurityConfiguration.BusinessAccess)]
public class CurrentUserController : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromServices] ICurrentUser currentUser)
    {
        return Ok(currentUser.UserId);
    }
}

public class JwtSecurityTests : IDisposable
{
    private const string UserId = "11111111-1111-4111-8111-111111111111";
    private readonly DevelopmentJwtTestTokens _tokens = new DevelopmentJwtTestTokens();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public JwtSecurityTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(CurrentUserController).Assembly);
                services.PostConfigure<JwtBearerOptions>(SecurityConfiguration.DevelopmentScheme, _tokens.Configure);
            });
        });
        _client = _factory.CreateClient();
    }

    private Task<HttpResponseMessage> RequestAsync(string token)
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.GetAsync("/tests/current-user");
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("Operator")]
    public async Task AuthorizedRolesReceiveCurrentUserId(string role)
    {
        var id = Guid.NewGuid();
        using var response = await RequestAsync(_tokens.Create(role, id.ToString()));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, await response.Content.ReadFromJsonAsync<Guid>());
    }

    [Fact]
    public async Task MissingTokenRequiresAuthentication()
    {
        using var response = await _client.GetAsync("/tests/current-user");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, value => value.Scheme == "Bearer");
    }

    [Fact]
    public async Task OtherRolesAreForbidden()
    {
        using var response = await RequestAsync(_tokens.Create("Guest", UserId));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("invalid", null)]
    [InlineData("00000000-0000-0000-0000-000000000000", null)]
    [InlineData("00000000-0000-0000-0000-000000000001", null)]
    [InlineData(UserId, UserId)]
    public async Task InvalidIdentityIsRejected(string? id, string? duplicate)
    {
        using var response = await RequestAsync(_tokens.Create("Operator", id, secondUserId: duplicate));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(true, false, null, null)]
    [InlineData(false, true, null, null)]
    [InlineData(false, false, "other-issuer", null)]
    [InlineData(false, false, null, "other-audience")]
    public async Task InvalidTokenIsRejected(bool expired, bool invalidSignature, string? issuer, string? audience)
    {
        var token = _tokens.Create("Administrator", UserId, expired, invalidSignature, issuer, audience);
        using var response = await RequestAsync(token);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SwaggerUsesBearerAndDocumentsProtectedOperations()
    {
        var html = await _client.GetStringAsync("/swagger/index.html");
        Assert.Contains("index.js", html);
        var configuration = await _client.GetStringAsync("/swagger/index.js");
        Assert.Contains("openapi/v1.json", configuration);
        var document = await _client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var bearer = document.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.Equal("JWT", bearer.GetProperty("bearerFormat").GetString());
        Assert.True(document.GetProperty("security")[0].TryGetProperty("Bearer", out _));
        var responses = document.GetProperty("paths").GetProperty("/tests/current-user")
            .GetProperty("get").GetProperty("responses");
        Assert.True(responses.TryGetProperty("401", out _));
        Assert.True(responses.TryGetProperty("403", out _));
    }

    [Fact]
    public async Task NormalApiDoesNotExposeTestController()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/tests/current-user");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}
