using AccountSystem.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountSystem.Infrastructure.Persistence.Configurations;

internal class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder.ToTable("Transactions", table =>
        {
            table.HasCheckConstraint("CK_Transactions_Amount", "[Amount] > 0");
            table.HasCheckConstraint("CK_Transactions_BalanceAfter", "[BalanceAfter] >= 0");
            table.HasCheckConstraint("CK_Transactions_Type", "[Type] IN (1, 2)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedOnAdd();
        builder.Property(x => x.CreatedDate).HasPrecision(7);
        builder.Property(x => x.Type).HasColumnType("tinyint");
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.BalanceAfter).HasPrecision(18, 2);
        builder.Property(x => x.Description).HasMaxLength(250).IsRequired();

        builder.HasIndex(x => new { x.AccountId, x.CreatedDate, x.Id })
            .IsDescending(false, true, true);
        builder.HasIndex(x => new { x.TransferId, x.Type })
            .IsUnique().HasDatabaseName("UX_Transactions_TransferId_Type");
        builder.HasIndex(x => new { x.TransferId, x.AccountId })
            .IsUnique().HasDatabaseName("UX_Transactions_TransferId_AccountId");

        builder.HasOne(x => x.Account).WithMany(x => x.Transactions)
            .HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne(x => x.Transfer).WithMany(x => x.Transactions)
            .HasForeignKey(x => x.TransferId).OnDelete(DeleteBehavior.NoAction);
    }
}
