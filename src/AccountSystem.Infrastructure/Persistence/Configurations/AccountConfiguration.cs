using AccountSystem.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountSystem.Infrastructure.Persistence.Configurations;

internal class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("Accounts", table =>
        {
            table.HasCheckConstraint("CK_Accounts_Balance", "[Balance] >= 0");
            table.HasCheckConstraint("CK_Accounts_AccountNumber", "LEN([AccountNumber]) > 0");
            table.HasCheckConstraint("CK_Accounts_DeletedBalance", "[IsDelete] = 0 OR [Balance] = 0");
            table.HasCheckConstraint("CK_Accounts_ActiveDelete", "[IsDelete] = 0 OR [IsActive] = 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedOnAdd();
        builder.Property(x => x.CreatedDate).HasPrecision(7);
        builder.Property(x => x.LastUpdatedDate).HasPrecision(7);
        builder.Property(x => x.IsActive).HasDefaultValue(true).HasSentinel(true);
        builder.Property(x => x.IsDelete).HasDefaultValue(false);
        builder.Property(x => x.AccountNumber).IsUnicode(false).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Balance).HasPrecision(18, 2).HasDefaultValue(0m);
        builder.Property(x => x.RowVersion).IsRowVersion().IsRequired();

        builder.HasIndex(x => x.AccountNumber).IsUnique().HasDatabaseName("UX_Accounts_AccountNumber");
        builder.HasIndex(x => x.CustomerId);

        builder.HasOne(x => x.Customer).WithMany(x => x.Accounts)
            .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.NoAction);
    }
}
