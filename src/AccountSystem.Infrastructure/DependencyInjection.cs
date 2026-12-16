using AccountSystem.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountSystem.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Configure la cadena de conexión 'AccountSystem'.");

        services.AddDbContext<AccountDbContext>(options => options.UseSqlServer(connectionString));
        return services;
    }
}
