using Kvitton.Domain.Quotas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class AnalysisQuotaPeriodConfiguration : IEntityTypeConfiguration<AnalysisQuotaPeriod>
{
    internal const string RowVersionProperty = "RowVersion";

    public void Configure(EntityTypeBuilder<AnalysisQuotaPeriod> builder)
    {
        builder.ToTable("AnalysisQuotaPeriods");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.PeriodKey)
            .HasMaxLength(QuotaPeriodKey.Length)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        builder.Property(p => p.LimitPages).IsRequired();
        builder.Property(p => p.ReservedPages).IsRequired();
        builder.Property(p => p.CompletedPages).IsRequired();
        builder.Property(p => p.ProviderReportedExhausted).IsRequired();
        builder.Property(p => p.ProviderExhaustedAtUtc);
        builder.Property(p => p.CreatedAtUtc).IsRequired();
        builder.Property(p => p.UpdatedAtUtc).IsRequired();

        builder.Property<byte[]>(RowVersionProperty).IsRowVersion();

        builder.HasIndex(p => p.PeriodKey).IsUnique();
    }
}
