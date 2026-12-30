using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class ReceiptImageConfiguration : IEntityTypeConfiguration<ReceiptImage>
{
    public void Configure(EntityTypeBuilder<ReceiptImage> builder)
    {
        builder.ToTable("ReceiptImages");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.ReceiptId).IsRequired();

        builder.Property(i => i.Content)
            .HasColumnType("varbinary(max)")
            .IsRequired();

        builder.Property(i => i.ContentType)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(i => i.OriginalFileName)
            .HasMaxLength(255);

        builder.Property(i => i.FileSizeBytes).IsRequired();

        builder.Property(i => i.Width);
        builder.Property(i => i.Height);

        builder.Property(i => i.FileHash).IsRequired();

        builder.Property(i => i.ThumbnailContent)
            .HasColumnType("varbinary(max)");

        builder.Property(i => i.UploadedAtUtc).IsRequired();

        builder.HasIndex(i => i.ReceiptId).IsUnique();

        builder.HasIndex(i => i.FileHash);

        builder.HasOne<Receipt>()
            .WithMany()
            .HasForeignKey(i => i.ReceiptId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
