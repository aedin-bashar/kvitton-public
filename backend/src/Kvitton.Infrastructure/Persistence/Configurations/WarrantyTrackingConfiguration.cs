using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;
using Kvitton.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public sealed class WarrantyTrackingConfiguration : IEntityTypeConfiguration<WarrantyTracking>
{
    public void Configure(EntityTypeBuilder<WarrantyTracking> builder)
    {
        builder.ToTable("WarrantyTrackings");

        builder.HasKey(w => w.Id);

        builder.Property(w => w.Id).ValueGeneratedNever();

        builder.Property(w => w.UserId).IsRequired();

        builder.Property(w => w.ReceiptId).IsRequired();

        builder.Property(w => w.ReceiptItemId);

        builder.Property(w => w.ProductName)
            .HasMaxLength(WarrantyTracking.MaxProductNameLength)
            .IsRequired();

        builder.Property(w => w.WarrantyMonths).IsRequired();

        builder.Property(w => w.PurchaseDate).HasColumnType("date").IsRequired();
        builder.Property(w => w.ExpiresOn).HasColumnType("date").IsRequired();

        builder.Property(w => w.ReminderSentAtUtc);

        builder.Property(w => w.Note).HasMaxLength(WarrantyTracking.MaxNoteLength);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(w => w.UserId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Receipt>()
            .WithMany()
            .HasForeignKey(w => w.ReceiptId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
