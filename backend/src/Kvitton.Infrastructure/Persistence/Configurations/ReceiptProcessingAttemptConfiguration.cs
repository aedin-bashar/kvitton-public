using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class ReceiptProcessingAttemptConfiguration
    : IEntityTypeConfiguration<ReceiptProcessingAttempt>
{
    public void Configure(EntityTypeBuilder<ReceiptProcessingAttempt> builder)
    {
        builder.ToTable("ReceiptProcessingAttempts");

        builder.HasKey(attempt => attempt.Id);

        builder.Property(attempt => attempt.ReceiptId).IsRequired();
        builder.Property(attempt => attempt.AttemptNumber).IsRequired();

        builder.Property(attempt => attempt.StartedAtUtc).IsRequired();
        builder.Property(attempt => attempt.FinishedAtUtc);
        builder.Property(attempt => attempt.DurationMs);

        builder.Property(attempt => attempt.Outcome).HasColumnType("tinyint").IsRequired();

        builder.Property(attempt => attempt.ProviderOperationId)
            .HasMaxLength(NewProcessingAttempt.MaxProviderOperationIdLength);
        builder.Property(attempt => attempt.ErrorCode)
            .HasMaxLength(NewProcessingAttempt.MaxErrorCodeLength);
        builder.Property(attempt => attempt.ErrorDetail)
            .HasMaxLength(NewProcessingAttempt.MaxErrorDetailLength);

        builder.Property(attempt => attempt.QuotaReservationId);

        builder.HasIndex(attempt => new { attempt.ReceiptId, attempt.AttemptNumber });

        builder.HasIndex(attempt => attempt.StartedAtUtc);

        builder.HasOne<Receipt>()
            .WithMany()
            .HasForeignKey(attempt => attempt.ReceiptId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
