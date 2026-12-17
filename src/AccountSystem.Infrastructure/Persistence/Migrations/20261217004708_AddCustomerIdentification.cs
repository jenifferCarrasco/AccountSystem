using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AccountSystem.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerIdentification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Identification",
                table: "Customers",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            // El orden por Id reproduce la numeración de los clientes del seed.
            migrationBuilder.Sql("""
                EXEC(N'WITH Numerados AS (
                    SELECT Identification, ROW_NUMBER() OVER (ORDER BY Id) AS Numero
                    FROM dbo.Customers
                )
                UPDATE Numerados SET Identification = CONCAT(''CLI-'', FORMAT(Numero, ''D12'', ''en-US''));');
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Identification",
                table: "Customers",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(20)",
                oldUnicode: false,
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Customers_Identification",
                table: "Customers",
                column: "Identification",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_Identification",
                table: "Customers",
                sql: "LEN(TRIM(CHAR(9) + CHAR(10) + CHAR(13) + ' ' FROM [Identification])) > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Customers_Identification",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_Identification",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Identification",
                table: "Customers");
        }
    }
}
