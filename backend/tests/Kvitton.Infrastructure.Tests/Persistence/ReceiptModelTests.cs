using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Configurations;
using Kvitton.Infrastructure.Persistence.Converters;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class ReceiptModelTests
{
    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static IEntityType Entity<T>()
    {
        using var context = CreateContext();

        return context.Model.FindEntityType(typeof(T))!;
    }

    [Fact]
    public void The_receipt_tables_are_mapped_under_the_names_the_spec_lists()
    {
        Assert.Equal("Receipts", Entity<Receipt>().GetTableName());
        Assert.Equal("ReceiptImages", Entity<ReceiptImage>().GetTableName());
        Assert.Equal("ReceiptItems", Entity<ReceiptItem>().GetTableName());
        Assert.Equal("ReceiptDuplicateFlags", Entity<ReceiptDuplicateFlag>().GetTableName());
    }

    [Fact]
    public void A_receipt_id_is_the_one_the_domain_minted_and_a_uniqueidentifier_in_the_database()
    {
        var id = Entity<Receipt>().FindProperty(nameof(Receipt.Id))!;

        Assert.IsType<ReceiptIdConverter>(id.GetValueConverter());
        Assert.Equal(typeof(Guid), id.GetValueConverter()!.ProviderClrType);

        Assert.Equal(ValueGenerated.Never, id.ValueGenerated);
    }

    [Fact]
    public void The_status_and_reason_columns_are_tinyint()
    {
        var receipt = Entity<Receipt>();

        Assert.Equal("tinyint", receipt.FindProperty(nameof(Receipt.Status))!.GetColumnType());
        Assert.Equal("tinyint", receipt.FindProperty(nameof(Receipt.WaitingReason))!.GetColumnType());
        Assert.Equal("tinyint", receipt.FindProperty(nameof(Receipt.FailureReason))!.GetColumnType());

        Assert.Equal("tinyint", receipt.FindProperty(nameof(Receipt.LocationSource))!.GetColumnType());
    }

    [Fact]
    public void The_location_columns_are_decimal_9_6_and_all_four_are_optional()
    {
        var receipt = Entity<Receipt>();

        foreach (var name in new[]
        {
            nameof(Receipt.Latitude),
            nameof(Receipt.Longitude),
            nameof(Receipt.LocationSource),
            nameof(Receipt.LocationCapturedAtUtc),
        })
        {
            Assert.True(receipt.FindProperty(name)!.IsNullable);
        }

        Assert.Equal("decimal(9,6)", receipt.FindProperty(nameof(Receipt.Latitude))!.GetColumnType());
        Assert.Equal("decimal(9,6)", receipt.FindProperty(nameof(Receipt.Longitude))!.GetColumnType());
    }

    [Fact]
    public void Soft_deleted_receipts_are_invisible_to_every_query()
    {
        using var context = CreateContext();

        var sql = context.Receipts.ToQueryString();

        Assert.Contains("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Seeing_a_deleted_receipt_is_something_a_query_has_to_ask_for()
    {
        using var context = CreateContext();

        var sql = context.Receipts.IgnoreQueryFilters().ToQueryString();

        Assert.DoesNotContain("[DeletedAtUtc] IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Reading_a_receipt_selects_no_image_bytes()
    {
        using var context = CreateContext();

        var sql = context.Receipts.ToQueryString();

        Assert.DoesNotContain("Content", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_only_things_loadable_through_a_receipt_are_its_own_lines_and_vat_breakdown()
    {
        Assert.Empty(Entity<ReceiptImage>().GetNavigations());

        var navigations = Entity<Receipt>().GetNavigations()
            .ToDictionary(navigation => navigation.Name);

        Assert.Equal(
            [nameof(Receipt.Items), nameof(Receipt.VatBreakdown)],
            navigations.Keys.OrderBy(name => name, StringComparer.Ordinal));

        var items = navigations[nameof(Receipt.Items)];
        var vat = navigations[nameof(Receipt.VatBreakdown)];

        Assert.Equal(typeof(ReceiptItem), items.TargetEntityType.ClrType);
        Assert.Equal("ReceiptItems", items.TargetEntityType.GetTableName());
        Assert.Equal(typeof(VatBreakdown), vat.TargetEntityType.ClrType);
        Assert.Equal("ReceiptVatDetails", vat.TargetEntityType.GetTableName());

        Assert.True(vat.TargetEntityType.IsOwned());

        Assert.All(
            navigations.Values,
            navigation => Assert.Equal(PropertyAccessMode.Field, navigation.GetPropertyAccessMode()));

        Assert.Empty(Entity<ReceiptItem>().GetNavigations());
    }

    [Fact]
    public void A_receipt_carries_the_rowversion_concurrency_token_of_the_spec()
    {
        var rowVersion = Entity<Receipt>().FindProperty(ReceiptConfiguration.RowVersionProperty)!;

        Assert.Equal("rowversion", rowVersion.GetColumnType());
        Assert.True(rowVersion.IsConcurrencyToken);
    }

    [Fact]
    public void The_receipt_indexes_are_the_ones_of_spec_7_2_whose_columns_exist()
    {
        var indexes = Entity<Receipt>().GetIndexes()
            .Select(i => string.Join(", ", i.Properties.Select(p => p.Name)))
            .OrderBy(columns => columns, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            [
                "CategoryClassificationRevision, CategoryProtectedByUser, UserId",
                "CategoryId",
                "MerchantId",
                "Status, WaitingSinceUtc",
                "UserId, DeletedAtUtc",
                "UserId, MerchantId",
                "UserId, Status",
                "UserId, TransactionDateValue",
            ],
            indexes);
    }

    [Fact]
    public void Every_extracted_field_is_stored_as_a_value_a_confidence_an_original_text_and_a_flag()
    {
        var receipt = Entity<Receipt>();

        Assert.Equal("char(3)", receipt.FindProperty(nameof(Receipt.CurrencyCode))!.GetColumnType());

        foreach (var (value, columnType) in new[]
        {
            ("MerchantNameRaw", "nvarchar(200)"),
            ("TransactionDateValue", "date"),
            ("TransactionTimeValue", "time"),
            ("SubtotalAmount", "decimal(18,2)"),
            ("TaxAmount", "decimal(18,2)"),
            ("TipAmount", "decimal(18,2)"),
            ("TotalAmount", "decimal(18,2)"),
        })
        {
            var mapped = receipt.FindProperty(value);

            Assert.NotNull(mapped);
            Assert.Equal(columnType, mapped.GetColumnType());

            Assert.True(mapped.IsNullable);
        }

        foreach (var field in new[]
        {
            "MerchantName",
            "TransactionDate",
            "TransactionTime",
            "Subtotal",
            "Tax",
            "Tip",
            "Total",
        })
        {
            var confidence = receipt.FindProperty($"{field}Confidence");

            Assert.NotNull(confidence);
            Assert.Equal("decimal(5,4)", confidence.GetColumnType());
            Assert.True(confidence.IsNullable);

            var originalText = receipt.FindProperty($"{field}OriginalText");

            Assert.NotNull(originalText);
            Assert.Equal(MerchantName.MaxLength, originalText.GetMaxLength());
            Assert.True(originalText.IsNullable);

            var corrected = receipt.FindProperty($"{field}WasUserCorrected");

            Assert.NotNull(corrected);
            Assert.False(corrected.IsNullable);
            Assert.Equal(false, corrected.GetDefaultValue());
        }
    }

    [Fact]
    public void The_date_and_the_time_keep_the_column_names_the_spec_gives_them()
    {
        using var context = CreateContext();

        var receipt = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Receipt))!;

        Assert.Equal(
            "TransactionDate",
            receipt.FindProperty("TransactionDateValue")!.GetColumnName());

        Assert.Equal(
            "TransactionTime",
            receipt.FindProperty("TransactionTimeValue")!.GetColumnName());

        var byDate = Assert.Single(
            receipt.GetIndexes(),
            i => i.Properties.Count == 2 && i.Properties[1].Name == "TransactionDateValue");

        Assert.Equal([false, true], byDate.IsDescending);
    }

    [Fact]
    public void One_image_per_receipt_and_the_hash_is_a_column_that_gets_looked_up()
    {
        var image = Entity<ReceiptImage>();

        var byReceipt = Assert.Single(
            image.GetIndexes(),
            i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(ReceiptImage.ReceiptId));
        Assert.True(byReceipt.IsUnique);

        var byHash = Assert.Single(
            image.GetIndexes(),
            i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(ReceiptImage.FileHash));

        Assert.False(byHash.IsUnique);
    }

    [Fact]
    public void The_image_is_a_blob_and_its_hash_is_a_fixed_thirty_two_bytes()
    {
        var image = Entity<ReceiptImage>();

        Assert.Equal("varbinary(max)", image.FindProperty(nameof(ReceiptImage.Content))!.GetColumnType());
        Assert.Equal("varbinary(max)", image.FindProperty(nameof(ReceiptImage.ThumbnailContent))!.GetColumnType());

        var hash = image.FindProperty(nameof(ReceiptImage.FileHash))!;

        Assert.Equal("binary(32)", hash.GetColumnType());
        Assert.IsType<FileHashConverter>(hash.GetValueConverter());
        Assert.IsType<FileHashComparer>(hash.GetValueComparer());
        Assert.False(hash.IsNullable);
    }

    [Fact]
    public void A_thumbnail_is_optional_and_a_picture_is_not()
    {
        var image = Entity<ReceiptImage>();

        Assert.True(image.FindProperty(nameof(ReceiptImage.ThumbnailContent))!.IsNullable);
        Assert.False(image.FindProperty(nameof(ReceiptImage.Content))!.IsNullable);
        Assert.True(image.FindProperty(nameof(ReceiptImage.OriginalFileName))!.IsNullable);
    }

    [Fact]
    public void Receipt_items_are_read_by_receipt_and_priced_the_way_receipts_are()
    {
        var item = Entity<ReceiptItem>();

        Assert.Single(
            item.GetIndexes(),
            i => i.Properties.Count == 1
                && i.Properties[0].Name == nameof(ReceiptItem.ReceiptId));

        Assert.Single(
            item.GetIndexes(),
            i => i.Properties.Count == 1
                && i.Properties[0].Name == nameof(ReceiptItem.NormalisedName));

        Assert.Equal("decimal(18,3)", item.FindProperty(nameof(ReceiptItem.Quantity))!.GetColumnType());
        Assert.Equal("decimal(18,2)", item.FindProperty(nameof(ReceiptItem.UnitPrice))!.GetColumnType());
        Assert.Equal("decimal(18,2)", item.FindProperty(nameof(ReceiptItem.TotalPrice))!.GetColumnType());
        Assert.Equal("decimal(5,2)", item.FindProperty(nameof(ReceiptItem.VatRate))!.GetColumnType());
        Assert.Equal("decimal(5,4)", item.FindProperty(nameof(ReceiptItem.Confidence))!.GetColumnType());
    }

    [Fact]
    public void The_item_grouping_key_is_a_mapped_property_now_and_no_longer_a_shadow_column()
    {
        var key = Entity<ReceiptItem>().FindProperty(nameof(ReceiptItem.NormalisedName))!;

        Assert.False(key.IsShadowProperty());
        Assert.True(key.IsNullable);
        Assert.Equal(ReceiptItemValues.MaxDescriptionLength, key.GetMaxLength());
        Assert.Equal("NormalisedName", key.GetColumnName());
    }

    [Fact]
    public void Receipts_and_items_now_point_at_categories_with_a_restrict_foreign_key()
    {
        foreach (var entity in new IEntityType[] { Entity<Receipt>(), Entity<ReceiptItem>() })
        {
            var categoryId = entity.FindProperty("CategoryId");

            Assert.NotNull(categoryId);
            Assert.True(categoryId.IsNullable);

            var foreignKey = Assert.Single(
                entity.GetForeignKeys(),
                fk => fk.PrincipalEntityType.ClrType == typeof(Category));

            Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
            Assert.Empty(foreignKey.PrincipalEntityType.GetNavigations());
        }

        Assert.Null(Entity<ReceiptItem>().FindProperty("MerchantId"));
        Assert.NotNull(Entity<Receipt>().FindProperty(nameof(Receipt.MerchantId)));
    }

    [Fact]
    public void Deleting_an_account_takes_its_receipts_images_and_items_with_it()
    {
        Assert.Equal(DeleteBehavior.Cascade, ForeignKeyTo<Receipt, ApplicationUser>().DeleteBehavior);
        Assert.Equal(DeleteBehavior.Cascade, ForeignKeyTo<ReceiptImage, Receipt>().DeleteBehavior);
        Assert.Equal(DeleteBehavior.Cascade, ForeignKeyTo<ReceiptItem, Receipt>().DeleteBehavior);

        static IForeignKey ForeignKeyTo<TDependent, TPrincipal>() =>
            Assert.Single(
                Entity<TDependent>().GetForeignKeys(),
                fk => fk.PrincipalEntityType.ClrType == typeof(TPrincipal));
    }

    [Fact]
    public void A_duplicate_flag_stores_its_kind_and_resolution_as_tinyint_and_its_score_as_a_fraction()
    {
        var flag = Entity<ReceiptDuplicateFlag>();

        Assert.Equal("tinyint", flag.FindProperty(nameof(ReceiptDuplicateFlag.MatchKind))!.GetColumnType());
        Assert.Equal("tinyint", flag.FindProperty(nameof(ReceiptDuplicateFlag.Resolution))!.GetColumnType());

        Assert.Equal("decimal(5,4)", flag.FindProperty(nameof(ReceiptDuplicateFlag.Score))!.GetColumnType());
    }

    [Fact]
    public void A_duplicate_flag_names_two_receipts_and_is_looked_up_by_either()
    {
        var flag = Entity<ReceiptDuplicateFlag>();

        foreach (var name in new[]
        {
            nameof(ReceiptDuplicateFlag.ReceiptId),
            nameof(ReceiptDuplicateFlag.MatchedReceiptId),
        })
        {
            var property = flag.FindProperty(name)!;

            Assert.IsType<ReceiptIdConverter>(property.GetValueConverter());
            Assert.False(property.IsNullable);
        }

        Assert.Equal(
            new[] { nameof(ReceiptDuplicateFlag.MatchedReceiptId), nameof(ReceiptDuplicateFlag.ReceiptId) },
            flag.GetIndexes()
                .Select(index => Assert.Single(index.Properties).Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray());
    }

    [Fact]
    public void Deleting_a_receipt_takes_the_flags_that_are_about_it_and_not_the_ones_that_point_at_it()
    {
        var foreignKeys = Entity<ReceiptDuplicateFlag>()
            .GetForeignKeys()
            .ToDictionary(fk => Assert.Single(fk.Properties).Name, fk => fk.DeleteBehavior);

        Assert.Equal(
            new Dictionary<string, DeleteBehavior>
            {
                [nameof(ReceiptDuplicateFlag.ReceiptId)] = DeleteBehavior.Cascade,
                [nameof(ReceiptDuplicateFlag.MatchedReceiptId)] = DeleteBehavior.NoAction,
            },
            foreignKeys);

        Assert.All(
            Entity<ReceiptDuplicateFlag>().GetForeignKeys(),
            fk => Assert.Equal(typeof(Receipt), fk.PrincipalEntityType.ClrType));
    }

    [Fact]
    public void Reading_duplicate_flags_touches_no_image_bytes()
    {
        using var context = CreateContext();

        BlobColumns.AreNotSelectedBy(context.Set<ReceiptDuplicateFlag>());
    }
}
