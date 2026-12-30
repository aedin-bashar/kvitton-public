using Kvitton.Application.Audit;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("AuditLogEntries");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.ActorUserId);

        builder.Property(entry => entry.ActorEmail)
            .HasMaxLength(NewAuditLogEntry.MaxActorEmailLength)
            .IsRequired();

        builder.Property(entry => entry.Action)
            .HasMaxLength(NewAuditLogEntry.MaxActionLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(entry => entry.TargetType)
            .HasMaxLength(NewAuditLogEntry.MaxTargetTypeLength)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(entry => entry.TargetId)
            .HasMaxLength(NewAuditLogEntry.MaxTargetIdLength)
            .IsRequired();

        builder.Property(entry => entry.Detail)
            .HasMaxLength(NewAuditLogEntry.MaxDetailLength)
            .IsRequired();

        builder.Property(entry => entry.IpAddress)
            .HasMaxLength(NewAuditLogEntry.MaxIpAddressLength)
            .IsUnicode(false);

        builder.Property(entry => entry.OccurredAtUtc).IsRequired();

        builder.HasIndex(entry => entry.OccurredAtUtc);

        builder.HasIndex(entry => new { entry.ActorUserId, entry.OccurredAtUtc });
    }
}
