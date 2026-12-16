using AccountSystem.Application.Abstractions;
using AccountSystem.Infrastructure.Persistence;
using AccountSystem.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AccountSystem.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Configure la cadena de conexión 'AccountSystem'.");

        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContext<AccountDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped(typeof(IRepositoryAsync<>), typeof(EfRepository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddSingleton<ITransferConflictDetector, TransferConflictDetector>();
        return services;
    }
}
