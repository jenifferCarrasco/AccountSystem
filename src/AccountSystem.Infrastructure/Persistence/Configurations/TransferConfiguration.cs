using AccountSystem.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountSystem.Infrastructure.Persistence.Configurations;

internal class TransferConfiguration : IEntityTypeConfiguration<Transfer>
{
    public void Configure(EntityTypeBuilder<Transfer> builder)
    {
        builder.ToTable("Transfers", table =>
        {
            table.HasCheckConstraint("CK_Transfers_Amount", "[Amount] > 0");
            table.HasCheckConstraint("CK_Transfers_DifferentAccounts", "[SourceAccountId] <> [DestinationAccountId]");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedOnAdd();
        builder.Property(x => x.CreatedDate).HasPrecision(7);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Description).HasMaxLength(250).IsRequired(false);

        builder.HasIndex(x => x.SourceAccountId);
        builder.HasIndex(x => x.DestinationAccountId);
        builder.HasIndex(x => new { x.CreatedById, x.IdempotencyKey })
            .IsUnique().HasDatabaseName("UX_Transfers_CreatedById_IdempotencyKey");

        builder.HasOne(x => x.SourceAccount).WithMany(x => x.OutgoingTransfers)
            .HasForeignKey(x => x.SourceAccountId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne(x => x.DestinationAccount).WithMany(x => x.IncomingTransfers)
            .HasForeignKey(x => x.DestinationAccountId).OnDelete(DeleteBehavior.NoAction);
    }
}
