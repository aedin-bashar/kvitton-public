using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public sealed class CategoryRuleConfiguration : IEntityTypeConfiguration<CategoryRule>
{
    private static readonly DateTimeOffset SeededAtUtc = new(2026, 8, 25, 0, 0, 0, TimeSpan.Zero);

    public void Configure(EntityTypeBuilder<CategoryRule> builder)
    {
        builder.ToTable("CategoryRules");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.Scope).HasColumnType("tinyint").IsRequired();
        builder.Property(r => r.UserId);
        builder.Property(r => r.CategoryId).IsRequired();
        builder.Property(r => r.MatchType).HasColumnType("tinyint").IsRequired();

        builder.Property(r => r.Pattern)
            .HasMaxLength(CategoryRule.PatternMaxLength)
            .IsRequired();

        builder.Property(r => r.Priority).IsRequired();
        builder.Property(r => r.CreatedAtUtc).IsRequired();
        builder.Property(r => r.TimesApplied).IsRequired();

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(r => r.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(r => new { r.Scope, r.UserId, r.Priority });

        builder.HasData(SeedSystemMerchantRules());
        builder.HasData(SeedItemRules());
    }

    private static IEnumerable<CategoryRule> SeedSystemMerchantRules()
    {
        var priority = 0;

        CategoryRule Rule(string id, Guid categoryId, string merchantName) => CategoryRule.CreateSystem(
            new CategoryRuleId(new Guid(id)),
            new CategoryId(categoryId),
            CategoryRuleMatchType.MerchantContains,
            NormalisedPattern(merchantName),
            ++priority,
            SeededAtUtc);

        return
        [
            Rule("e24ec537-8ca8-480a-8c88-636497be78d2", SystemCategoryIds.Livsmedel, "ICA"),
            Rule("e7886b5c-fc78-4674-b8a7-d783e8a3c157", SystemCategoryIds.Livsmedel, "Coop"),
            Rule("a50c9ac9-e592-4ab8-b6aa-2b1da2d62294", SystemCategoryIds.Livsmedel, "Willys"),
            Rule("7780a5ca-27c6-471c-9d83-fad42da26c5f", SystemCategoryIds.Livsmedel, "Hemköp"),
            Rule("63b5709e-2bcc-47c6-b026-339d5ac83de0", SystemCategoryIds.Livsmedel, "Lidl"),
            Rule("fb9bd7a8-340c-43a7-bdbe-ceb98769c459", SystemCategoryIds.Livsmedel, "City Gross"),
            Rule("47406aac-8ffb-4680-9ccd-acb802b9f845", SystemCategoryIds.Livsmedel, "Systembolaget"),

            Rule("b5000979-8a72-40ff-94c9-19fba909af19", SystemCategoryIds.Drivmedel, "Circle K"),
            Rule("f8642d37-ceda-4a8f-a23f-4e461728df9d", SystemCategoryIds.Drivmedel, "OKQ8"),
            Rule("d84e6423-1c3b-4872-81a0-90fa0ece6f99", SystemCategoryIds.Drivmedel, "Preem"),
            Rule("99f93ad4-0489-4a2f-a01b-220ee7622f8b", SystemCategoryIds.Drivmedel, "St1"),
            Rule("4705d76c-79a1-40c9-935f-46b47f89233e", SystemCategoryIds.Drivmedel, "Ingo"),

            Rule("44eb1556-3272-4f82-836f-2ab720d5f9c0", SystemCategoryIds.HalsaApotek, "Apotek Hjärtat"),
            Rule("eb08ae9c-d2d5-4f00-aa17-f898b7d10715", SystemCategoryIds.HalsaApotek, "Kronans Apotek"),
            Rule("d58cfeaf-9ada-4a67-9fb3-969b9af52e39", SystemCategoryIds.HalsaApotek, "Apoteket"),

            Rule("0a4186d9-bdcf-44b6-b024-d87a4a89384f", SystemCategoryIds.KladerSkor, "H&M"),
            Rule("72516b71-6e20-40d3-9b2e-e7c91a45410e", SystemCategoryIds.KladerSkor, "Lindex"),
            Rule("afce916b-17b7-4a29-ac13-f7cb6e5d0258", SystemCategoryIds.KladerSkor, "Kappahl"),

            Rule("75ca1582-084d-47ac-a9cc-1d9a4eddfbc5", SystemCategoryIds.Elektronik, "Elgiganten"),
            Rule("80e34f31-ed5d-4e5b-b523-d2696a34639d", SystemCategoryIds.Elektronik, "Power"),
            Rule("0ae687a9-51fc-4814-aae6-cb59049b907a", SystemCategoryIds.Elektronik, "NetOnNet"),
            Rule("dae6a01b-bf16-49f9-a3f6-44857df63b75", SystemCategoryIds.Elektronik, "Kjell & Company"),

            Rule("37acb6e3-d117-4539-a7c9-47126f3ef7d2", SystemCategoryIds.ByggTradgard, "Clas Ohlson"),
            Rule("6105427d-90c3-4ec2-b97f-d6d517b9dec7", SystemCategoryIds.ByggTradgard, "Jula"),
            Rule("9247c542-6389-48e9-b4ae-0aacfd1587ea", SystemCategoryIds.ByggTradgard, "Byggmax"),
            Rule("8a6af8bc-069b-4434-ae40-7494a8a4f8af", SystemCategoryIds.ByggTradgard, "Bauhaus"),

            Rule("88a44118-f8dc-4f7a-87f6-9d90f26ce60f", SystemCategoryIds.HemInredning, "IKEA"),

            Rule("e9e6fd74-7c7c-4f7d-8910-97b461a997e8", SystemCategoryIds.TransportResor, "SL"),
            Rule("4a5da718-f4b8-427f-b417-2d0672981bd6", SystemCategoryIds.TransportResor, "Västtrafik"),
            Rule("f4c7d074-3416-4a11-9ffd-baa699b5fb40", SystemCategoryIds.TransportResor, "SJ"),

            Rule("f1700000-0000-4000-8000-000000000001", SystemCategoryIds.KladerSkor, "Stadium"),
            Rule("f1700000-0000-4000-8000-000000000002", SystemCategoryIds.KladerSkor, "Dressmann"),
            Rule("f1700000-0000-4000-8000-000000000003", SystemCategoryIds.Livsmedel, "Orient Food"),
            Rule("f1700000-0000-4000-8000-000000000004", SystemCategoryIds.Livsmedel, "Willy:s"),

        ];
    }

    private static IEnumerable<CategoryRule> SeedItemRules()
    {
        var keywords = new (Guid Category, string Pattern)[]
        {
            (SystemCategoryIds.Livsmedel, "potatis"),
            (SystemCategoryIds.Livsmedel, "päron"),
            (SystemCategoryIds.Livsmedel, "persika"),
            (SystemCategoryIds.Livsmedel, "nektarin"),
            (SystemCategoryIds.Livsmedel, "plommon"),
            (SystemCategoryIds.Livsmedel, "bananer"),
            (SystemCategoryIds.Livsmedel, "vitkål"),
            (SystemCategoryIds.Livsmedel, "mandel naturell"),
            (SystemCategoryIds.Livsmedel, "cashew naturell"),
            (SystemCategoryIds.Livsmedel, "snabbkaffe"),
            (SystemCategoryIds.Livsmedel, "tunnbröd"),
            (SystemCategoryIds.Livsmedel, "godmorgon apelsin"),
            (SystemCategoryIds.HemInredning, "avfallspåsar"),
            (SystemCategoryIds.HemInredning, "effekt klor"),
            (SystemCategoryIds.HemInredning, "kulörtvätt"),
            (SystemCategoryIds.KladerSkor, "puma shuffle"),
            (SystemCategoryIds.KladerSkor, "frank dandy"),
        };
        for (var index = 0; index < keywords.Length; index++)
        {
            yield return CategoryRule.CreateSystem(
                new CategoryRuleId(new Guid($"f1700000-0000-4000-8100-{index + 1:000000000000}")),
                new CategoryId(keywords[index].Category), CategoryRuleMatchType.ItemContains,
                NormalisedPattern(keywords[index].Pattern), 100 + index, SeededAtUtc);
        }
    }

    private static string NormalisedPattern(string merchantName)
    {
        if (!MerchantName.TryFrom(merchantName, out var name))
        {
            throw new InvalidOperationException(
                $"'{merchantName}' cannot be normalised into a category rule pattern.");
        }

        return name.NormalisedKey;
    }
}
