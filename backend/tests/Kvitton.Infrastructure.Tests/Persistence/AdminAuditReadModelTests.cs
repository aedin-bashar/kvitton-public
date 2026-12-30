using Kvitton.Application.Admin;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AdminAuditReadModelTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AdminAuditReadModelTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task An_empty_trail_is_a_page_with_no_rows()
    {
        var page = await ListAsync(Tag()).ConfigureAwait(true);

        Assert.Equal(0, page.TotalCount);
        Assert.Empty(page.Rows);
    }

    [RequiresSqlServerFact]
    public async Task The_search_term_reaches_the_action_the_email_and_the_target_id()
    {
        var tag = Tag();

        await SeedAsync(action: $"admin.user.{tag}_changed", actorEmail: "chefen@example.com", targetId: "irrelevant")
            .ConfigureAwait(true);
        await SeedAsync(action: "admin.settings.updated", actorEmail: $"{tag}@example.com", targetId: "irrelevant")
            .ConfigureAwait(true);
        await SeedAsync(action: "admin.merchant.merged", actorEmail: "chefen@example.com", targetId: tag)
            .ConfigureAwait(true);
        await SeedAsync(action: "admin.receipt.requeued", actorEmail: "chefen@example.com", targetId: "unrelated")
            .ConfigureAwait(true);

        var page = await ListAsync(tag).ConfigureAwait(true);

        Assert.Equal(3, page.TotalCount);
    }

    [RequiresSqlServerFact]
    public async Task The_page_is_newest_first()
    {
        var tag = Tag();

        var first = await SeedAsync(action: $"admin.{tag}.one", occurredAtUtc: Noon.AddMinutes(-10)).ConfigureAwait(true);
        var second = await SeedAsync(action: $"admin.{tag}.two", occurredAtUtc: Noon).ConfigureAwait(true);

        var page = await ListAsync(tag).ConfigureAwait(true);

        Assert.Equal(second, page.Rows[0].Id);
        Assert.Equal(first, page.Rows[1].Id);
    }

    [RequiresSqlServerFact]
    public async Task It_pages_the_trail()
    {
        var tag = Tag();

        for (var i = 0; i < 5; i++)
        {
            await SeedAsync(action: $"admin.{tag}.entry{i}", occurredAtUtc: Noon.AddMinutes(i)).ConfigureAwait(true);
        }

        var page = await ListAsync(tag, skip: 0, take: 2).ConfigureAwait(true);
        var lastPage = await ListAsync(tag, skip: 4, take: 2).ConfigureAwait(true);

        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.Rows.Count);
        Assert.Single(lastPage.Rows);
    }

    private static string Tag() => Guid.NewGuid().ToString("N")[..12];

    private async Task<AdminAuditPage> ListAsync(string search, int skip = 0, int take = 50)
    {
        await using var context = _database.CreateContext();

        return await new SqlAdminAuditReadModel(context)
            .ListAsync(new AdminAuditListCriteria(search, skip, take))
            .ConfigureAwait(true);
    }

    private async Task<Guid> SeedAsync(
        string action,
        string actorEmail = "chefen@example.com",
        string targetId = "target",
        DateTimeOffset? occurredAtUtc = null)
    {
        var id = Guid.NewGuid();

        await using var context = _database.CreateContext();

        context.Set<AuditLogEntry>().Add(new AuditLogEntry
        {
            Id = id,
            ActorUserId = Guid.NewGuid(),
            ActorEmail = actorEmail,
            Action = action,
            TargetType = "User",
            TargetId = targetId,
            Detail = "seeded for a test",
            IpAddress = "127.0.0.1",
            OccurredAtUtc = occurredAtUtc ?? Noon,
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
