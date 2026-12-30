using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvitton.Infrastructure.Persistence.Migrations;

public partial class BackfillUserProfiles : Migration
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
                SELECT 1 FROM [UserProfiles] p WHERE p.[UserId] = u.[Id]
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
