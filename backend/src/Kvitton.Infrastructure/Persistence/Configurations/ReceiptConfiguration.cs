using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    internal const string RowVersionProperty = "RowVersion";

    internal const string MerchantNameRawProperty = "MerchantNameRaw";

    private const string TransactionDateColumn = "TransactionDate";

    internal const string TransactionDateProperty = "TransactionDateValue";

    internal const string TotalAmountProperty = "TotalAmount";

    internal const string SubtotalAmountProperty = "SubtotalAmount";

    internal const string TaxAmountProperty = "TaxAmount";

    internal const string TipAmountProperty = "TipAmount";

    private const string TransactionTimeColumn = "TransactionTime";

    internal const string TransactionTimeProperty = "TransactionTimeValue";

    public void Configure(EntityTypeBuilder<Receipt> builder)
    {
        builder.ToTable("Receipts");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.UserId).IsRequired();

        builder.Property(r => r.Status).HasColumnType("tinyint").IsRequired();
        builder.Property(r => r.WaitingReason).HasColumnType("tinyint");
        builder.Property(r => r.FailureReason).HasColumnType("tinyint");

        builder.Property(r => r.WaitingSinceUtc);
        builder.Property(r => r.NextAutomaticRetryAtUtc);
        builder.Property(r => r.LastProcessingAttemptAtUtc);
        builder.Property(r => r.ProcessingAttemptCount).IsRequired();
        builder.Property(r => r.AnalysisRevision);
        builder.Property(r => r.RequestedAnalysisRevision);
        builder.Property(r => r.AnalysisProtectedByUser);
        builder.Property(r => r.ItemsRemovedByUser).HasDefaultValue(false);
        builder.Property(r => r.AnalysisIssues).HasConversion<int>();
        builder.Property(r => r.AnalyzedAtUtc);
        builder.Ignore(r => r.Reanalysis);
        builder.Property(r => r.ConfirmedAtUtc);
        builder.Property(r => r.CreatedAtUtc).IsRequired();
        builder.Property(r => r.UpdatedAtUtc).IsRequired();

        builder.Property(r => r.CategoryId);
        builder.Property(r => r.CategoryProtectedByUser).HasDefaultValue(false);
        builder.Property(r => r.CategoryClassificationRevision).HasDefaultValue(0);
        builder.Ignore(r => r.CanRefreshCategory);
        builder.HasIndex(r => new { r.CategoryClassificationRevision, r.CategoryProtectedByUser, r.UserId });

        builder.Property(r => r.IsBusinessExpense).HasDefaultValue(false).IsRequired();

        builder.Property(r => r.ReturnDeadlineDate).HasColumnType("date");

        builder.Property(r => r.Latitude).HasColumnType("decimal(9,6)");
        builder.Property(r => r.Longitude).HasColumnType("decimal(9,6)");
        builder.Property(r => r.LocationSource).HasColumnType("tinyint");
        builder.Property(r => r.LocationCapturedAtUtc);

        ConfigureExtractedFields(builder);

        builder.Property(r => r.DeletedAtUtc);

        builder.Property<byte[]>(RowVersionProperty).IsRowVersion();

        builder.HasQueryFilter(r => r.DeletedAtUtc == null);

        builder.HasIndex(r => new { r.UserId, r.Status });

        builder.HasIndex(r => new { r.Status, r.WaitingSinceUtc });

        builder.HasIndex(r => new { r.UserId, r.DeletedAtUtc });

        builder.HasIndex(nameof(Receipt.UserId), TransactionDateProperty)
            .IsDescending(false, true);

        builder.HasIndex(r => new { r.UserId, r.MerchantId });

        builder
            .HasMany(r => r.Items)
            .WithOne()
            .HasForeignKey(item => item.ReceiptId)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .Metadata
            .FindNavigation(nameof(Receipt.Items))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(r => r.VatBreakdown, vat =>
        {
            vat.ToTable("ReceiptVatDetails");
            vat.WithOwner().HasForeignKey("ReceiptId");
            vat.Property<int>("Id");
            vat.HasKey("Id");
            vat.Property(v => v.Rate).HasColumnType("decimal(5,2)");
            vat.Property(v => v.Amount).HasColumnType("decimal(18,2)").IsRequired();
            vat.Property(v => v.Confidence).HasColumnType("decimal(5,4)");
            vat.HasIndex("ReceiptId");
        });

        builder
            .Metadata
            .FindNavigation(nameof(Receipt.VatBreakdown))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Merchant>()
            .WithMany()
            .HasForeignKey(r => r.MerchantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(r => r.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureExtractedFields(EntityTypeBuilder<Receipt> builder)
    {
        builder.Property<string?>(nameof(Receipt.CurrencyCode))
            .HasColumnType($"char({Money.CurrencyCodeLength})");

        builder.Property<string?>(MerchantNameRawProperty).HasMaxLength(MerchantName.MaxLength);
        Confidence(builder, "MerchantNameConfidence");
        OriginalText(builder, "MerchantNameOriginalText");
        Corrected(builder, "MerchantNameWasUserCorrected");

        builder.Property<DateOnly?>(TransactionDateProperty)
            .HasColumnName(TransactionDateColumn)
            .HasColumnType("date");
        Confidence(builder, "TransactionDateConfidence");
        OriginalText(builder, "TransactionDateOriginalText");
        Corrected(builder, "TransactionDateWasUserCorrected");

        builder.Property<TimeOnly?>(TransactionTimeProperty)
            .HasColumnName(TransactionTimeColumn)
            .HasColumnType("time");
        Confidence(builder, "TransactionTimeConfidence");
        OriginalText(builder, "TransactionTimeOriginalText");
        Corrected(builder, "TransactionTimeWasUserCorrected");

        Amount(builder, "SubtotalAmount");
        Confidence(builder, "SubtotalConfidence");
        OriginalText(builder, "SubtotalOriginalText");
        Corrected(builder, "SubtotalWasUserCorrected");

        Amount(builder, "TaxAmount");
        Confidence(builder, "TaxConfidence");
        OriginalText(builder, "TaxOriginalText");
        Corrected(builder, "TaxWasUserCorrected");

        Amount(builder, "TipAmount");
        Confidence(builder, "TipConfidence");
        OriginalText(builder, "TipOriginalText");
        Corrected(builder, "TipWasUserCorrected");

        Amount(builder, TotalAmountProperty);
        Confidence(builder, "TotalConfidence");
        OriginalText(builder, "TotalOriginalText");
        Corrected(builder, "TotalWasUserCorrected");
    }

    private static void Amount(EntityTypeBuilder<Receipt> builder, string property) =>
        builder.Property<decimal?>(property).HasColumnType("decimal(18,2)");

    private static void Confidence(EntityTypeBuilder<Receipt> builder, string property) =>
        builder.Property<decimal?>(property).HasColumnType("decimal(5,4)");

    private static void OriginalText(EntityTypeBuilder<Receipt> builder, string property) =>
        builder.Property<string?>(property).HasMaxLength(MerchantName.MaxLength);

    private static void Corrected(EntityTypeBuilder<Receipt> builder, string property) =>
        builder.Property<bool>(property).HasDefaultValue(false).IsRequired();
}
