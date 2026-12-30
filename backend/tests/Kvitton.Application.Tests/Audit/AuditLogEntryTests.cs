using Kvitton.Application.Audit;

namespace Kvitton.Application.Tests.Audit;

public class AuditLogEntryTests
{
    private static readonly DateTimeOffset Occurred = new(2026, 9, 2, 14, 30, 0, TimeSpan.Zero);

    private static NewAuditLogEntry Entry(
        string action = "admin.user.quota_cap_changed",
        string targetType = "User",
        string targetId = "8f1c",
        string detail = "Raised the monthly cap from 25 to 40.",
        string actorEmail = "admin@kvitton.test",
        DateTimeOffset? occurredAtUtc = null,
        Guid? actorUserId = null,
        string? ipAddress = "203.0.113.7") =>
        NewAuditLogEntry.For(
            action,
            targetType,
            targetId,
            detail,
            actorEmail,
            occurredAtUtc ?? Occurred,
            actorUserId,
            ipAddress);

    [Fact]
    public void Each_string_longer_than_its_column_is_cut_and_says_so()
    {
        var entry = NewAuditLogEntry.For(
            new string('a', 200),
            new string('t', 200),
            new string('i', 200),
            new string('d', 4000),
            new string('e', 400) + "@kvitton.test",
            Occurred,
            ipAddress: new string('9', 80));

        Assert.Equal(NewAuditLogEntry.MaxActionLength, entry.Action.Length);
        Assert.Equal(NewAuditLogEntry.MaxTargetTypeLength, entry.TargetType.Length);
        Assert.Equal(NewAuditLogEntry.MaxTargetIdLength, entry.TargetId.Length);
        Assert.Equal(NewAuditLogEntry.MaxDetailLength, entry.Detail.Length);
        Assert.Equal(NewAuditLogEntry.MaxActorEmailLength, entry.ActorEmail.Length);
        Assert.Equal(NewAuditLogEntry.MaxIpAddressLength, entry.IpAddress!.Length);

        Assert.EndsWith("…", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_column_lengths_are_the_numbers_the_spec_lists()
    {
        Assert.Equal(100, NewAuditLogEntry.MaxActionLength);
        Assert.Equal(100, NewAuditLogEntry.MaxTargetTypeLength);
        Assert.Equal(100, NewAuditLogEntry.MaxTargetIdLength);
        Assert.Equal(2000, NewAuditLogEntry.MaxDetailLength);
        Assert.Equal(256, NewAuditLogEntry.MaxActorEmailLength);
        Assert.Equal(45, NewAuditLogEntry.MaxIpAddressLength);
    }

    [Fact]
    public void What_fits_is_stored_as_it_was_given()
    {
        var actor = Guid.NewGuid();

        var entry = Entry(actorUserId: actor);

        Assert.Equal("admin.user.quota_cap_changed", entry.Action);
        Assert.Equal("User", entry.TargetType);
        Assert.Equal("8f1c", entry.TargetId);
        Assert.Equal("Raised the monthly cap from 25 to 40.", entry.Detail);
        Assert.Equal("admin@kvitton.test", entry.ActorEmail);
        Assert.Equal("203.0.113.7", entry.IpAddress);
        Assert.Equal(actor, entry.ActorUserId);
    }

    [Fact]
    public void Surrounding_whitespace_is_trimmed()
    {
        Assert.Equal("locked", Entry(action: "  locked\r\n").Action);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_row_with_no_action_is_refused(string? action)
    {
        Assert.ThrowsAny<ArgumentException>(() => Entry(action: action!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_row_with_no_target_or_no_actor_is_refused(string? blank)
    {
        Assert.ThrowsAny<ArgumentException>(() => Entry(targetType: blank!));
        Assert.ThrowsAny<ArgumentException>(() => Entry(targetId: blank!));
        Assert.ThrowsAny<ArgumentException>(() => Entry(detail: blank!));
        Assert.ThrowsAny<ArgumentException>(() => Entry(actorEmail: blank!));
    }

    [Fact]
    public void An_event_with_no_signed_in_actor_or_no_caller_is_still_a_row()
    {
        var entry = NewAuditLogEntry.For(
            "system.retention.swept",
            "Receipt",
            "—",
            "Removed 3 soft-deleted receipts past retention.",
            "system@kvitton.test",
            Occurred);

        Assert.Null(entry.ActorUserId);
        Assert.Null(entry.IpAddress);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_ip_address_is_stored_as_null(string? ip)
    {
        Assert.Null(Entry(ipAddress: ip).IpAddress);
    }

    [Fact]
    public void The_instant_is_written_down_in_utc_whatever_offset_it_arrived_in()
    {
        var stockholm = new DateTimeOffset(2026, 9, 2, 16, 30, 0, TimeSpan.FromHours(2));

        var entry = Entry(occurredAtUtc: stockholm);

        Assert.Equal(TimeSpan.Zero, entry.OccurredAtUtc.Offset);
        Assert.Equal(Occurred, entry.OccurredAtUtc);
    }
}
