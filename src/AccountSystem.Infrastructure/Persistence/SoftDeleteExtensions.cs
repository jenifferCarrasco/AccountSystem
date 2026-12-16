using System.Linq.Expressions;
using AccountSystem.Domain.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AccountSystem.Infrastructure.Persistence;

internal static class SoftDeleteExtensions
{
    private const string FilterName = "SoftDelete";

    internal static void ApplySoftDeleteFilters(this ModelBuilder builder)
    {
        foreach (var type in builder.Model.GetEntityTypes())
        {
            if (!typeof(ISoftDelete).IsAssignableFrom(type.ClrType))
                continue;

            var row = Expression.Parameter(type.ClrType, "row");
            var visible = Expression.Not(Expression.Property(row, nameof(ISoftDelete.IsDelete)));
            builder.Entity(type.ClrType).HasQueryFilter(FilterName, Expression.Lambda(visible, row));
        }
    }

    internal static IQueryable<T> WithHistoricalAccounts<T>(this IQueryable<T> query) where T : class
    {
        // Las relaciones obligatorias generan INNER JOIN y podrían ocultar movimientos.
        return query.IgnoreQueryFilters(new[] { FilterName });
    }
}
