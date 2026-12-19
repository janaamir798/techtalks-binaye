using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Binaye.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LedgerAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // BR-05: the ledger is append-only. The application never updates or deletes entries;
            // this trigger makes the database refuse it too, even for someone using SQL directly.
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_LedgerEntries_AppendOnly ON LedgerEntries
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM deleted)
                        THROW 51000, 'The ledger is append-only: entries cannot be changed or deleted.', 1;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER TR_LedgerEntries_AppendOnly;");
        }
    }
}
