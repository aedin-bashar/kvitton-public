using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class ReceiptItemConfiguration : IEntityTypeConfiguration<ReceiptItem>
{
    public void Configure(EntityTypeBuilder<ReceiptItem> builder)
    {
        builder.ToTable("ReceiptItems");

        builder.HasKey(i => i.Id);

        builder.Property(i => i.Id).ValueGeneratedNever();

        builder.Property(i => i.ReceiptId).IsRequired();

        builder.Property(i => i.Description)
            .HasMaxLength(ReceiptItemValues.MaxDescriptionLength)
            .IsRequired();

        builder.Property(i => i.NormalisedName)
            .HasMaxLength(NormalisedItemName.MaxLength);

        builder.Property(i => i.Quantity).HasColumnType("decimal(18,3)");

        builder.Property(i => i.UnitPrice).HasColumnType("decimal(18,2)");
        builder.Property(i => i.TotalPrice).HasColumnType("decimal(18,2)");

        builder.Property(i => i.VatRate).HasColumnType("decimal(5,2)");

        builder.Property(i => i.ProductCode)
            .HasMaxLength(ReceiptItemValues.MaxProductCodeLength);

        builder.Property(i => i.Confidence).HasColumnType("decimal(5,4)");

        builder.Property(i => i.SortOrder).IsRequired();

        builder.Property(i => i.CategoryId);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(i => i.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(i => i.WasUserCorrected)
            .HasDefaultValue(false)
            .IsRequired();

        builder.HasIndex(i => i.ReceiptId);

        builder
            .HasIndex(i => i.NormalisedName)
            .IncludeProperties(i => new
            {
                i.ReceiptId,
                i.Description,
                i.Quantity,
                i.UnitPrice,
                i.TotalPrice,
            });
    }
}
