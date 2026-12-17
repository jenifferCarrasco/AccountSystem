using AccountSystem.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountSystem.Infrastructure.Persistence.Configurations;

internal class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers", table =>
        {
            table.HasCheckConstraint("CK_Customers_Identification", "LEN(TRIM(CHAR(9) + CHAR(10) + CHAR(13) + ' ' FROM [Identification])) > 0");
            table.HasCheckConstraint("CK_Customers_FirstName", "LEN([FirstName]) > 0");
            table.HasCheckConstraint("CK_Customers_LastName", "LEN([LastName]) > 0");
            table.HasCheckConstraint("CK_Customers_ActiveDelete", "[IsDelete] = 0 OR [IsActive] = 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedOnAdd();
        builder.Property(x => x.CreatedDate).HasPrecision(7);
        builder.Property(x => x.LastUpdatedDate).HasPrecision(7);
        builder.Property(x => x.IsActive).HasDefaultValue(true).HasSentinel(true);
        builder.Property(x => x.IsDelete).HasDefaultValue(false);
        builder.Property(x => x.Identification).IsUnicode(false).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.Identification).IsUnique().HasDatabaseName("UX_Customers_Identification");
        builder.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.LastName).HasMaxLength(100).IsRequired();
    }
}
