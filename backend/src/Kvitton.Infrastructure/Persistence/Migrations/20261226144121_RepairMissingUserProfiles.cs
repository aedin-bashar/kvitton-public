using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class RepairMissingUserProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            INSERT INTO [UserProfiles]
                ([Id], [UserId], [DisplayName], [LanguageCode], [CurrencyCode], [CreatedAtUtc], [UpdatedAtUtc])
            SELECT
                NEWID(), u.[Id], N'', 'sv', 'SEK', SYSUTCDATETIME(), SYSUTCDATETIME()
            FROM [Users] u
            WHERE NOT EXISTS (
                SELECT 1 FROM [UserProfiles] p WITH (UPDLOCK, HOLDLOCK) WHERE p.[UserId] = u.[Id]
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Profiles may have been edited since the upgrade. Preserve them on rollback.
    }
}
