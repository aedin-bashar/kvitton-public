using Kvitton.Domain.Quotas;
using Kvitton.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class UserQuotaUsageConfiguration : IEntityTypeConfiguration<UserQuotaUsage>
{
    internal const string RowVersionProperty = "RowVersion";

    public void Configure(EntityTypeBuilder<UserQuotaUsage> builder)
    {
        builder.ToTable("UserQuotaUsages");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.Property(u => u.UserId).IsRequired();

        builder.Property(u => u.PeriodKey)
            .HasMaxLength(QuotaPeriodKey.Length)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        builder.Property(u => u.PagesUsed).IsRequired();
        builder.Property(u => u.PagesReserved).IsRequired();

        builder.Property(u => u.CapOverride);

        builder.Property(u => u.BonusPages).HasDefaultValue(0).IsRequired();

        builder.Property(u => u.UpdatedAtUtc).IsRequired();

        builder.Property<byte[]>(RowVersionProperty).IsRowVersion();

        builder.HasIndex(u => new { u.UserId, u.PeriodKey }).IsUnique();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(u => u.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
