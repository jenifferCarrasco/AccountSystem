using AccountSystem.API.Security;
using AccountSystem.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("AccountSystem") ?? string.Empty);
builder.AddApiSecurity();
builder.Services.AddControllers();
builder.Services.AddApiOpenApi();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("../openapi/v1.json", "AccountSystem API v1");
    });
}

app.MapControllers();

app.Run();

public partial class Program
{
}
