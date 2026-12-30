using Kvitton.Application;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Configurations;
using Kvitton.Infrastructure.Persistence.Entities;
using Kvitton.Infrastructure.Tests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Infrastructure.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class CategoryRecoveryTests(SqlServerDatabase database)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    [RequiresSqlServerTheory]
    [InlineData("Stadium Outlet", "puma shuffle", "KladerSkor")]
    [InlineData("Dressmann AB(329)", "Florida SF Stretch Lt. Grey", "KladerSkor")]
    [InlineData("Orient Food", "potatis", "Livsmedel")]
    [InlineData("WiLLY:S", "SNABBKAFFE REFILL", "Livsmedel")]
    [InlineData("IKEA MALMÖ", "BYÅS", "HemInredning")]
    [InlineData("Testboden Malmö Mitt", "Avfallspåsar knytsnö", "HemInredning")]
    public async Task Uploaded_sample_merchants_and_items_have_useful_categories(string name, string item, string expected)
    {
        await using var context = database.CreateContext();
        var owner = await UserAsync(context);
        var merchant = Merchant.FirstSeen(MerchantName.From(name), Now);
        context.Merchants.Add(merchant);
        var receipt = Reading(owner, name, item);
        receipt.FileUnder(merchant, Now);
        using var provider = Services(context, owner);
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ICategoryClassifier>().ClassifyAsync(receipt, merchant, Now);
        var wanted = expected switch
        {
            "KladerSkor" => SystemCategoryIds.KladerSkor,
            "Livsmedel" => SystemCategoryIds.Livsmedel,
            _ => SystemCategoryIds.HemInredning,
        };
        Assert.Equal(new CategoryId(wanted), receipt.CategoryId);
        Assert.False(receipt.CategoryProtectedByUser);
        if (name.StartsWith("ÖoB", StringComparison.Ordinal))
        {
            Assert.Null(merchant.DefaultCategoryId);
        }
    }

    [RequiresSqlServerFact]
    public async Task Legacy_fallbacks_improve_without_OCR_and_manual_choices_and_other_owners_stay_untouched()
    {
        await using var context = database.CreateContext();
        var owner = await UserAsync(context); var stranger = await UserAsync(context);
        var merchant = Merchant.FirstSeen(MerchantName.From("Stadium Outlet"), Now);
        context.Merchants.Add(merchant);
        context.Entry(merchant).Property(shop => shop.DefaultCategoryId).CurrentValue = Category.FallbackId;
        var automatic = Reading(owner, "Stadium Outlet", "Unknown item");
        automatic.FileUnder(merchant, Now);
        automatic.CompleteExtraction(Now);
        var manual = Saved(owner, "Dressmann"); manual.CorrectCategory(Category.FallbackId, Now.AddMinutes(1));
        var other = Saved(stranger, "Orient Food");
        context.Receipts.AddRange(automatic, manual, other);
        context.Entry(automatic).Property(receipt => receipt.AnalysisProtectedByUser).CurrentValue = true;
        await context.SaveChangesAsync();
        var source = new SqlCategoryRefreshSource(context);
        Assert.Single(await source.ListPendingAsync(owner, 50, CancellationToken.None));
        using var provider = Services(context, owner);
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICategoryRefreshService>();
        var result = await service.RefreshBatchAsync(CancellationToken.None);
        Assert.True(result.Committed); Assert.Equal(1, result.Updated);
        Assert.Equal(new CategoryId(SystemCategoryIds.KladerSkor), automatic.CategoryId);
        await context.Entry(merchant).ReloadAsync();
        Assert.Equal(new CategoryId(SystemCategoryIds.KladerSkor), merchant.DefaultCategoryId);
        Assert.Equal(Category.FallbackId, manual.CategoryId); Assert.True(manual.CategoryProtectedByUser);
        Assert.Null(other.CategoryId);
        Assert.True(automatic.AnalysisProtectedByUser); Assert.Equal(0, automatic.AnalysisRevision);
        Assert.Equal(ReceiptStatus.NeedsReview, automatic.Status);
        Assert.Equal(0, (await service.RefreshBatchAsync(CancellationToken.None)).Attempted);
        Assert.False(await context.Set<ReceiptImage>().AnyAsync(image => image.ReceiptId == automatic.Id));
    }

    [RequiresSqlServerFact]
    public async Task A_manual_category_racing_a_repair_wins_the_optimistic_write()
    {
        var owner = Guid.Empty; ReceiptId id;
        await using (var seed = database.CreateContext())
        {
            owner = await UserAsync(seed);
            var receipt = Saved(owner, "Stadium Outlet"); id = receipt.Id;
            seed.Receipts.Add(receipt); await seed.SaveChangesAsync();
        }
        await using var repair = database.CreateContext();
        var pending = Assert.Single(await new SqlCategoryRefreshSource(repair).ListPendingAsync(owner, 50, CancellationToken.None));
        await using (var manual = database.CreateContext())
        {
            var receipt = await manual.Receipts.SingleAsync(receipt => receipt.Id == id);
            receipt.CorrectCategory(Category.FallbackId, Now.AddMinutes(1));
            await manual.SaveChangesAsync();
        }
        using var provider = Services(repair, owner); using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ICategoryClassifier>().ClassifyAsync(pending, null, Now);
        Assert.False(await new KvittonUnitOfWork(repair).TrySaveChangesAsync());
        await using var check = database.CreateContext();
        var persisted = await check.Receipts.SingleAsync(receipt => receipt.Id == id);
        Assert.Equal(Category.FallbackId, persisted.CategoryId); Assert.True(persisted.CategoryProtectedByUser);
        Assert.Equal(0, persisted.CategoryClassificationRevision);
    }

    [RequiresSqlServerFact]
    public async Task Pending_query_has_no_images_and_excludes_deleted_processing_and_attempted_rows()
    {
        await using var context = database.CreateContext(); var owner = await UserAsync(context);
        var deleted = Saved(owner, "Stadium"); deleted.Delete(Now);
        var processing = Reading(owner, "Stadium", "unknown");
        var attempted = Saved(owner, "Unknown"); attempted.RefreshAutomaticCategory([], [], null, Now);
        context.Receipts.AddRange(deleted, processing, attempted); await context.SaveChangesAsync();
        Assert.Empty(await new SqlCategoryRefreshSource(context).ListPendingAsync(owner, 50, CancellationToken.None));
        var sql = SqlCategoryRefreshSource.Pending(context).Where(receipt => receipt.UserId == owner).ToQueryString();
        Assert.DoesNotContain("ReceiptImages", sql, StringComparison.Ordinal);
        Assert.Contains("UserId", sql, StringComparison.Ordinal);
        Assert.Contains("DeletedAtUtc", sql, StringComparison.Ordinal);
    }

    [RequiresSqlServerFact]
    public async Task Discovery_translates_and_batches_are_capped_before_materialising_items()
    {
        await using var context = database.CreateContext();
        var owner = await UserAsync(context);
        context.Receipts.AddRange(Enumerable.Range(0, 51).Select(_ => Saved(owner, "Unknown shop")));
        await context.SaveChangesAsync();
        var source = new SqlCategoryRefreshSource(context);
        var discovered = await source.FindNextOwnerAsync(CancellationToken.None);
        Assert.NotNull(discovered);
        Assert.NotEmpty(await source.ListPendingAsync(discovered.Value, 50, CancellationToken.None));
        Assert.Equal(50, (await source.ListPendingAsync(owner, 1000, CancellationToken.None)).Count);
        Assert.Single(await source.ListPendingAsync(owner, 1, CancellationToken.None));
    }

    private static ServiceProvider Services(KvittonDbContext context, Guid owner)
    {
        var services = new ServiceCollection(); services.AddKvittonApplication();
        services.AddSingleton<ICategoryRuleRepository>(new SqlCategoryRuleRepository(context));
        services.AddSingleton<IMerchantRepository>(new SqlMerchantRepository(context));
        services.AddSingleton<ICategoryRefreshSource>(new OwnerSource(new SqlCategoryRefreshSource(context), owner));
        services.AddSingleton<IUnitOfWork>(new KvittonUnitOfWork(context));
        services.AddSingleton<IClock>(new Clock());
        return services.BuildServiceProvider(validateScopes: true);
    }
    private sealed class Clock : IClock { public DateTimeOffset UtcNow => Now; }
    private sealed class OwnerSource(ICategoryRefreshSource source, Guid owner) : ICategoryRefreshSource
    {
        public Task<IReadOnlyList<Merchant>> ListMerchantsAsync(IReadOnlyCollection<MerchantId> ids, CancellationToken cancellationToken) =>
            source.ListMerchantsAsync(ids, cancellationToken);
        public Task<Guid?> FindNextOwnerAsync(CancellationToken cancellationToken) => Task.FromResult<Guid?>(owner);
        public Task<IReadOnlyList<Receipt>> ListPendingAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
            source.ListPendingAsync(userId, limit, cancellationToken);
    }
    private static Receipt Saved(Guid owner, string name)
    {
        var receipt = Reading(owner, name, "Unknown item"); receipt.CompleteExtraction(Now); return receipt;
    }
    private static Receipt Reading(Guid owner, string name, string item)
    {
        var receipt = Receipt.Upload(ReceiptId.New(), owner, Now); receipt.Queue(Now); receipt.BeginProcessing(Now);
        receipt.RecordExtraction(new ReceiptReading
        {
            Merchant = ExtractedField<MerchantName>.Extracted(MerchantName.From(name), 0.99m),
            Total = ExtractedField<Money>.Extracted(Money.From(100m, "SEK"), 0.99m),
            Items = [new ReceiptItemReading(ReceiptItemValues.From(item, 1m, 100m, 100m), 0.99m)],
        }, Now);
        return receipt;
    }
    private static async Task<Guid> UserAsync(KvittonDbContext context)
    {
        var id = Guid.NewGuid(); var email = $"category-{id:N}@kvitton.test";
        context.Users.Add(new ApplicationUser(email) { Id = id, Email = email, EmailConfirmed = true, SecurityStamp = Guid.NewGuid().ToString("N") });
        await context.SaveChangesAsync(); return id;
    }
}
