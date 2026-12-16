using AccountSystem.Application.Abstractions;
using AccountSystem.Application.Common;
using AccountSystem.Domain.Common.Interfaces;
using AccountSystem.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountSystem.Infrastructure.Persistence;

public class AccountDbContext : DbContext
{
    private readonly TimeProvider _clock;
    private readonly ICurrentUser _currentUser;

    public AccountDbContext(DbContextOptions<AccountDbContext> options, TimeProvider clock,
        ICurrentUser currentUser) : base(options)
    {
        _clock = clock;
        _currentUser = currentUser;
        // Convertir las bajas en actualizaciones antes de procesar relaciones obligatorias.
        ChangeTracker.CascadeDeleteTiming = CascadeTiming.OnSaveChanges;
    }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<Transaction> Transactions => Set<Transaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AccountDbContext).Assembly);
        modelBuilder.ApplySoftDeleteFilters();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PrepareChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void PrepareChanges()
    {
        var changes = ChangeTracker.Entries<ICreationAudit>()
            .Where(entry => entry.State != EntityState.Unchanged).ToArray();
        if (changes.Length == 0)
            return;

        if (changes.Any(entry => entry.State != EntityState.Added && entry.Entity is not IAuditable))
            throw new InvalidOperationException("No se permite modificar ni eliminar el historial financiero.");

        var userId = _currentUser.UserId;
        if (!userId.HasValue || !UserIdentity.IsValid(userId.Value))
            throw new UnauthorizedAccessException("Se requiere un usuario autenticado válido para guardar cambios.");

        var now = _clock.GetUtcNow();
        foreach (var entry in changes)
        {
            PrepareSoftDelete(entry);
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedById = userId.Value;
                entry.Entity.CreatedDate = now;
                if (entry.Entity is IAuditable created)
                {
                    created.LastUpdatedById = null;
                    created.LastUpdatedDate = null;
                }
            }
            else if (entry.Entity is IAuditable updated)
            {
                var creator = entry.Property(x => x.CreatedById);
                var date = entry.Property(x => x.CreatedDate);
                creator.CurrentValue = creator.OriginalValue;
                date.CurrentValue = date.OriginalValue;
                creator.IsModified = false;
                date.IsModified = false;
                updated.LastUpdatedById = userId.Value;
                updated.LastUpdatedDate = now;
            }
        }
    }

    private static void PrepareSoftDelete(EntityEntry<ICreationAudit> entry)
    {
        if (entry.Entity is not ISoftDelete row || (entry.State != EntityState.Deleted && !row.IsDelete))
            return;

        if (row is Account account && (account.Balance != 0m ||
            entry.Property<decimal>(nameof(Account.Balance)).OriginalValue != 0m))
            throw new InvalidOperationException("No se puede eliminar una cuenta con balance distinto de cero.");

        if (entry.State == EntityState.Deleted)
        {
            entry.CurrentValues.SetValues(entry.OriginalValues);
            entry.State = EntityState.Unchanged;
        }

        row.IsDelete = true;
        if (row is IIsActive active)
            active.IsActive = false;
    }
}
