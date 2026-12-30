using Kvitton.Application.Audit;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class AuditLogEntryModelTests
{
    private static readonly DateTimeOffset Occurred = new(2026, 9, 2, 14, 30, 0, TimeSpan.Zero);

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static IEntityType Entity()
    {
        using var context = CreateContext();

        return context.Model.FindEntityType(typeof(AuditLogEntry))!;
    }

    private static NewAuditLogEntry Entry() =>
        NewAuditLogEntry.For(
            "admin.user.locked",
            "User",
            Guid.NewGuid().ToString(),
            "Locked the account after a support request.",
            "admin@kvitton.test",
            Occurred,
            Guid.NewGuid(),
            "203.0.113.7");

    [Fact]
    public void The_table_is_mapped_under_the_name_the_spec_lists()
    {
        Assert.Equal("AuditLogEntries", Entity().GetTableName());
    }

    [Fact]
    public void The_text_columns_are_the_lengths_the_writer_clamps_to()
    {
        var entity = Entity();

        Assert.Equal(
            NewAuditLogEntry.MaxActorEmailLength,
            entity.FindProperty(nameof(AuditLogEntry.ActorEmail))!.GetMaxLength());
        Assert.Equal(
            NewAuditLogEntry.MaxActionLength,
            entity.FindProperty(nameof(AuditLogEntry.Action))!.GetMaxLength());
        Assert.Equal(
            NewAuditLogEntry.MaxTargetTypeLength,
            entity.FindProperty(nameof(AuditLogEntry.TargetType))!.GetMaxLength());
        Assert.Equal(
            NewAuditLogEntry.MaxTargetIdLength,
            entity.FindProperty(nameof(AuditLogEntry.TargetId))!.GetMaxLength());
        Assert.Equal(
            NewAuditLogEntry.MaxDetailLength,
            entity.FindProperty(nameof(AuditLogEntry.Detail))!.GetMaxLength());
        Assert.Equal(
            NewAuditLogEntry.MaxIpAddressLength,
            entity.FindProperty(nameof(AuditLogEntry.IpAddress))!.GetMaxLength());

        Assert.Equal(100, NewAuditLogEntry.MaxActionLength);
        Assert.Equal(100, NewAuditLogEntry.MaxTargetTypeLength);
        Assert.Equal(100, NewAuditLogEntry.MaxTargetIdLength);
        Assert.Equal(2000, NewAuditLogEntry.MaxDetailLength);
    }

    [Fact]
    public void The_actor_id_and_the_ip_are_nullable_and_nothing_else_is()
    {
        var entity = Entity();

        Assert.True(entity.FindProperty(nameof(AuditLogEntry.ActorUserId))!.IsNullable);
        Assert.True(entity.FindProperty(nameof(AuditLogEntry.IpAddress))!.IsNullable);

        Assert.False(entity.FindProperty(nameof(AuditLogEntry.ActorEmail))!.IsNullable);
        Assert.False(entity.FindProperty(nameof(AuditLogEntry.Action))!.IsNullable);
        Assert.False(entity.FindProperty(nameof(AuditLogEntry.TargetType))!.IsNullable);
        Assert.False(entity.FindProperty(nameof(AuditLogEntry.TargetId))!.IsNullable);
        Assert.False(entity.FindProperty(nameof(AuditLogEntry.Detail))!.IsNullable);
        Assert.False(entity.FindProperty(nameof(AuditLogEntry.OccurredAtUtc))!.IsNullable);
    }

    [Fact]
    public void Both_readings_of_the_log_have_an_index()
    {
        var indexes = Entity()
            .GetIndexes()
            .Select(index => string.Join(",", index.Properties.Select(property => property.Name)))
            .ToArray();

        Assert.Contains(nameof(AuditLogEntry.OccurredAtUtc), indexes);
        Assert.Contains("ActorUserId,OccurredAtUtc", indexes);
    }

    [Fact]
    public void An_audit_row_outlives_the_account_it_is_about()
    {
        Assert.Empty(Entity().GetForeignKeys());
        Assert.False(Entity().FindProperty(nameof(AuditLogEntry.ActorUserId))!.IsForeignKey());
    }

    [Fact]
    public void The_audit_row_belongs_to_no_aggregate()
    {
        using var context = CreateContext();

        Assert.Empty(Entity().GetNavigations());
        Assert.DoesNotContain(
            context.Model.FindEntityType(typeof(Kvitton.Infrastructure.Identity.ApplicationUser))!.GetNavigations(),
            navigation => navigation.TargetEntityType.ClrType == typeof(AuditLogEntry));
    }

    [Fact]
    public void A_row_is_staged_and_not_written()
    {
        using var context = CreateContext();

        new SqlAuditLog(context).Add(Entry());

        var entry = Assert.Single(context.ChangeTracker.Entries<AuditLogEntry>());

        Assert.Equal(EntityState.Added, entry.State);
    }

    [Fact]
    public void Everything_the_caller_decided_reaches_the_row_unchanged()
    {
        using var context = CreateContext();

        var actor = Guid.NewGuid();
        var target = Guid.NewGuid().ToString();

        new SqlAuditLog(context).Add(NewAuditLogEntry.For(
            "admin.user.quota_cap_changed",
            "User",
            target,
            "Raised the monthly cap from 25 to 40.",
            "admin@kvitton.test",
            Occurred,
            actor,
            "203.0.113.7"));

        var row = context.ChangeTracker.Entries<AuditLogEntry>().Single().Entity;

        Assert.Equal(actor, row.ActorUserId);
        Assert.Equal("admin@kvitton.test", row.ActorEmail);
        Assert.Equal("admin.user.quota_cap_changed", row.Action);
        Assert.Equal("User", row.TargetType);
        Assert.Equal(target, row.TargetId);
        Assert.Equal("Raised the monthly cap from 25 to 40.", row.Detail);
        Assert.Equal("203.0.113.7", row.IpAddress);
        Assert.Equal(Occurred, row.OccurredAtUtc);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        using var context = CreateContext();

        var log = new SqlAuditLog(context);

        Assert.Throws<ArgumentNullException>(() => log.Add(null!));
        Assert.Throws<ArgumentNullException>(() => new SqlAuditLog(null!));
    }
}
