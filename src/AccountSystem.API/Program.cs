using AccountSystem.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("AccountSystem") ?? string.Empty);
builder.Services.AddControllers();

var app = builder.Build();

app.MapControllers();

app.Run();
