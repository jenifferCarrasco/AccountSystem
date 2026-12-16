using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AccountSystem.Application.Common;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountSystem.IntegrationTests.Api;

public class TestRequest : IRequest<string>
{
    public string Scenario { get; set; } = string.Empty;
}

public class TestRequestHandler : IRequestHandler<TestRequest, string>
{
    public Task<string> Handle(TestRequest request, CancellationToken cancellationToken)
    {
        switch (request.Scenario)
        {
            case "missing":
                throw new NotFoundException("El registro no existe.");
            case "conflict":
                throw new ConflictException("La clave ya fue utilizada.");
            case "concurrency":
                throw new DbUpdateConcurrencyException("Detalle interno de SQL.");
            case "business":
                throw new BusinessException("Fondos insuficientes.");
            case "cancelled":
                throw new OperationCanceledException();
            case "failure":
                throw new InvalidOperationException("SELECT * FROM DatosPrivados");
            default:
                return Task.FromResult("Solicitud válida.");
        }
    }
}

[ApiController]
[Route("tests/errors")]
public class ErrorsController : ControllerBase
{
    private readonly IMediator _mediator;

    public ErrorsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet("{scenario}")]
    public async Task<IActionResult> Get(string scenario, CancellationToken cancellationToken)
    {
        var request = new TestRequest { Scenario = scenario };
        return Ok(await _mediator.Send(request, cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> Post([FromBody] TestRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _mediator.Send(request, cancellationToken));
    }
}

public class ErrorTests : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ErrorTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(ErrorsController).Assembly);
                services.AddTransient<IRequestHandler<TestRequest, string>, TestRequestHandler>();
                services.AddValidatorsFromAssembly(typeof(TestRequestValidator).Assembly);
            });
        });
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task ValidRequestReachesMediatorHandler()
    {
        Assert.Equal("Solicitud válida.", await _client.GetStringAsync("/tests/errors/valid"));
    }

    [Fact]
    public async Task InvalidRequestGroupsErrorsByField()
    {
        using var response = await _client.GetAsync("/tests/errors/x");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var messages = body.GetProperty("errors").GetProperty("Scenario");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("El escenario es demasiado corto.", messages[0].GetString());
    }

    [Fact]
    public async Task InvalidJsonReturnsSpanishValidationProblem()
    {
        using var content = new StringContent("{", System.Text.Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync("/tests/errors", content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("La solicitud contiene errores de validación.", body.GetProperty("title").GetString());
        Assert.DoesNotContain("BytePositionInLine", body.GetRawText());
        Assert.NotEmpty(body.GetProperty("errors").EnumerateObject());
    }

    [Theory]
    [InlineData("missing", 404, "El registro no existe.")]
    [InlineData("conflict", 409, "La clave ya fue utilizada.")]
    [InlineData("concurrency", 409, "Conflicto de concurrencia.")]
    [InlineData("business", 422, "Fondos insuficientes.")]
    [InlineData("cancelled", 503, "Se canceló el procesamiento de la solicitud.")]
    [InlineData("failure", 500, "Ocurrió un error interno al procesar la solicitud.")]
    public async Task ErrorsReturnSafeProblemDetails(string scenario, int status, string message)
    {
        using var response = await _client.GetAsync("/tests/errors/" + scenario);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(status, body.GetProperty("status").GetInt32());
        Assert.True(body.GetProperty("title").GetString() == message ||
            body.GetProperty("detail").GetString() == message);
        var json = body.GetRawText();
        Assert.DoesNotContain("DatosPrivados", json);
        Assert.DoesNotContain("Detalle interno", json);
        Assert.DoesNotContain("InvalidOperationException", json);
        Assert.DoesNotContain("stackTrace", json, StringComparison.OrdinalIgnoreCase);
        if (status == 500)
            Assert.False(body.TryGetProperty("detail", out _));
    }

    [Fact]
    public async Task NormalApiDoesNotExposeErrorController()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/tests/errors/valid");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}
