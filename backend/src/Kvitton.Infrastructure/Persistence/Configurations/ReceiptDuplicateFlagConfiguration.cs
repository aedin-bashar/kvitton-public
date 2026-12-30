using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class ReceiptDuplicateFlagConfiguration : IEntityTypeConfiguration<ReceiptDuplicateFlag>
{
    public void Configure(EntityTypeBuilder<ReceiptDuplicateFlag> builder)
    {
        builder.ToTable("ReceiptDuplicateFlags");

        builder.HasKey(f => f.Id);

        builder.Property(f => f.ReceiptId).IsRequired();
        builder.Property(f => f.MatchedReceiptId).IsRequired();

        builder.Property(f => f.MatchKind).HasColumnType("tinyint").IsRequired();
        builder.Property(f => f.Resolution).HasColumnType("tinyint").IsRequired();

        builder.Property(f => f.Score).HasColumnType("decimal(5,4)").IsRequired();

        builder.Property(f => f.DetectedAtUtc).IsRequired();
        builder.Property(f => f.ResolvedAtUtc);

        builder.HasIndex(f => f.ReceiptId);
        builder.HasIndex(f => f.MatchedReceiptId);

        builder.HasOne<Receipt>()
            .WithMany()
            .HasForeignKey(f => f.ReceiptId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Receipt>()
            .WithMany()
            .HasForeignKey(f => f.MatchedReceiptId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
