using Kvitton.Domain.Quotas;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class AnalysisQuotaReservationConfiguration : IEntityTypeConfiguration<AnalysisQuotaReservation>
{
    public void Configure(EntityTypeBuilder<AnalysisQuotaReservation> builder)
    {
        builder.ToTable("AnalysisQuotaReservations");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.ReceiptId).IsRequired();
        builder.Property(r => r.UserId).IsRequired();

        builder.Property(r => r.PeriodKey)
            .HasMaxLength(QuotaPeriodKey.Length)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        builder.Property(r => r.PageCount).IsRequired();

        builder.Property(r => r.Status).HasColumnType("tinyint").IsRequired();

        builder.Property(r => r.ReservedAtUtc).IsRequired();
        builder.Property(r => r.CompletedAtUtc);

        builder.HasIndex(r => r.ReceiptId);

        builder.HasIndex(r => new { r.PeriodKey, r.Status });

        builder.HasOne<Receipt>()
            .WithMany()
            .HasForeignKey(r => r.ReceiptId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
