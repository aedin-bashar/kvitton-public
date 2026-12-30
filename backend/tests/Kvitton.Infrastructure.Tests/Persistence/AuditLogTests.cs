using Kvitton.Application.Audit;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class AuditLogTests
{
    private static readonly DateTimeOffset Occurred = new(2026, 9, 2, 14, 30, 0, TimeSpan.Zero);

    private readonly SqlServerDatabase _database;

    public AuditLogTests(SqlServerDatabase database) => _database = database;

    [RequiresSqlServerFact]
    public async Task A_row_is_written_and_read_back_whole()
    {
        var actor = await SeedUserAsync().ConfigureAwait(true);
        var target = Guid.NewGuid().ToString();

        var entry = NewAuditLogEntry.For(
            "admin.user.quota_cap_changed",
            "User",
            target,
            new string('d', 4000),
            "admin@kvitton.test",
            Occurred,
            actor,
            "203.0.113.7");

        await using (var context = _database.CreateContext())
        {
            new SqlAuditLog(context).Add(entry);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var row = await context.Set<AuditLogEntry>()
                .SingleAsync(candidate => candidate.TargetId == target)
                .ConfigureAwait(true);

            Assert.Equal(actor, row.ActorUserId);
            Assert.Equal("admin@kvitton.test", row.ActorEmail);
            Assert.Equal("admin.user.quota_cap_changed", row.Action);
            Assert.Equal("User", row.TargetType);
            Assert.Equal("203.0.113.7", row.IpAddress);
            Assert.Equal(Occurred, row.OccurredAtUtc);
            Assert.Equal(NewAuditLogEntry.MaxDetailLength, row.Detail.Length);
        }
    }

    [RequiresSqlServerFact]
    public async Task Deleting_the_actor_leaves_the_audit_row_standing()
    {
        var actor = await SeedUserAsync().ConfigureAwait(true);
        var target = Guid.NewGuid().ToString();

        await using (var context = _database.CreateContext())
        {
            new SqlAuditLog(context).Add(NewAuditLogEntry.For(
                "admin.user.deleted",
                "User",
                target,
                "Erased the account at the user's request (GDPR, spec §20).",
                "gone@kvitton.test",
                Occurred,
                actor));

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var user = await context.Users.SingleAsync(u => u.Id == actor).ConfigureAwait(true);

            context.Users.Remove(user);

            await context.SaveChangesAsync().ConfigureAwait(true);
        }

        await using (var context = _database.CreateContext())
        {
            var row = await context.Set<AuditLogEntry>()
                .SingleAsync(candidate => candidate.TargetId == target)
                .ConfigureAwait(true);

            Assert.Equal(actor, row.ActorUserId);
            Assert.Equal("gone@kvitton.test", row.ActorEmail);
        }
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.NewGuid();
        var address = $"audit-{id:N}@kvitton.test";

        await using var context = _database.CreateContext();

        context.Users.Add(new ApplicationUser(address)
        {
            Id = id,
            Email = address,
            NormalizedUserName = address.ToUpperInvariant(),
            NormalizedEmail = address.ToUpperInvariant(),
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });

        await context.SaveChangesAsync().ConfigureAwait(true);

        return id;
    }
}
