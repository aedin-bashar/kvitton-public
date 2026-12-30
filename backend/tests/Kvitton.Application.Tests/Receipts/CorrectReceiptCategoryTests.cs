using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Categories;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class CorrectReceiptCategoryTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset CorrectedAt = UploadedAt.AddMinutes(9);

    private static readonly CategoryId Livsmedel = new(Guid.NewGuid());

    private static readonly CategoryId Drycker = new(Guid.NewGuid());

    [Fact]
    public async Task A_genuine_correction_is_applied_and_committed()
    {
        var world = World.WithReceiptInReview(Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker);

        Assert.True(result.IsSuccess);
        Assert.Equal(Drycker, world.Receipt.CategoryId);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Allowed_on_a_confirmed_receipt_with_no_reopen()
    {
        var world = World.WithReceiptIn(ReceiptStatus.Confirmed, Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker);

        Assert.True(result.IsSuccess);
        Assert.Equal(Drycker, world.Receipt.CategoryId);
    }

    [Fact]
    public async Task A_receipt_that_is_not_there_is_not_found()
    {
        var world = World.WithReceiptInReview(Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker, id: ReceiptId.New());

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_account_s_receipt_answers_exactly_as_one_that_does_not_exist()
    {
        var world = World.WithReceiptInReview(Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker, userId: Guid.NewGuid());

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task A_receipt_outside_needs_review_and_confirmed_is_refused(ReceiptStatus status)
    {
        var world = World.WithReceiptIn(status, categorized: null);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker);

        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_category_id_that_names_no_row_is_refused()
    {
        var world = World.WithReceiptInReview(Livsmedel);

        var result = await world.HandleAsync(Drycker);

        Assert.Equal(CategoryErrors.NotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Equal(Livsmedel, world.Receipt.CategoryId);
    }

    [Fact]
    public async Task Resubmitting_the_category_the_receipt_already_has_teaches_nothing()
    {
        var world = World.WithFiledReceiptInReview(Livsmedel, "ICA Maxi Sickla");
        world.Categories.Categories.Add(SystemCategory(Livsmedel));

        var result = await world.HandleAsync(Livsmedel);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.RuleLearned);
        Assert.Empty(world.CategoryRules.Added);
    }

    [Fact]
    public async Task A_genuine_change_on_a_filed_receipt_learns_a_personal_rule()
    {
        var world = World.WithFiledReceiptInReview(Livsmedel, "ICA Maxi Sickla");
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker);

        var learned = Assert.Single(world.CategoryRules.Added);
        Assert.Equal(world.Receipt.UserId, learned.UserId);
        Assert.Equal(Drycker, learned.CategoryId);
        Assert.Equal(CategoryRuleMatchType.MerchantExact, learned.MatchType);
        Assert.Equal("ica maxi sickla", learned.Pattern);

        Assert.True(result.Value.RuleLearned);
    }

    [Fact]
    public async Task A_genuine_change_on_a_receipt_filed_under_no_shop_learns_nothing()
    {
        var world = World.WithReceiptInReview(Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.RuleLearned);
        Assert.Empty(world.CategoryRules.Added);
    }

    [Fact]
    public async Task The_instant_stamped_is_the_application_s_clock()
    {
        var world = World.WithReceiptInReview(Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        await world.HandleAsync(Drycker);

        Assert.Equal(CorrectedAt, world.Receipt.UpdatedAtUtc);
    }

    [Fact]
    public async Task The_token_reaches_the_repository_and_the_commit()
    {
        using var cancellation = new CancellationTokenSource();
        var world = World.WithReceiptInReview(Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        await world.HandleAsync(Drycker, cancellation.Token);

        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    [Fact]
    public async Task A_caller_with_no_identity_is_refused()
    {
        var world = World.WithReceiptInReview(Livsmedel);
        world.Categories.Categories.Add(SystemCategory(Drycker));

        var result = await world.HandleAsync(Drycker, userId: Guid.Empty);

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private static Category SystemCategory(CategoryId id) => Category.CreateSystem(
        id,
        key: id.Value.ToString(),
        nameSv: "Test",
        nameEn: "Test",
        iconName: "test",
        colorHex: "#0d9488",
        sortOrder: 0);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        private World(Receipt receipt)
        {
            Receipt = receipt;
            Repository = new FakeReceiptRepository();
            Repository.Added.Add(receipt);
            UnitOfWork = new FakeUnitOfWork(Repository);

            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IReceiptRepository>(Repository);
            services.AddSingleton<ICategoryRepository>(Categories);
            services.AddSingleton<ICategoryRuleRepository>(CategoryRules);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(CorrectedAt));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public Receipt Receipt { get; }

        public FakeReceiptRepository Repository { get; }

        public FakeCategoryRepository Categories { get; } = new();

        public FakeCategoryRuleRepository CategoryRules { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; }

        public static World WithReceiptInReview(CategoryId? categorized) =>
            WithReceiptIn(ReceiptStatus.NeedsReview, categorized);

        public static World WithFiledReceiptInReview(CategoryId categorized, string merchantName)
        {
            var world = WithReceiptIn(ReceiptStatus.NeedsReview, categorized, merchantName);

            var merchant = Merchant.FirstSeen(MerchantName.From(merchantName), UploadedAt);

            world.Receipt.FileUnder(merchant, UploadedAt.AddSeconds(15));

            return world;
        }

        public static World WithReceiptIn(
            ReceiptStatus status,
            CategoryId? categorized,
            string? merchantName = null)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

            if (status is ReceiptStatus.Uploaded)
            {
                return new World(receipt);
            }

            receipt.Queue(UploadedAt.AddSeconds(1));

            if (status is ReceiptStatus.Queued)
            {
                return new World(receipt);
            }

            if (status is ReceiptStatus.WaitingForQuota)
            {
                receipt.WaitForQuota(
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    UploadedAt.AddSeconds(11),
                    null);
                return new World(receipt);
            }

            receipt.BeginProcessing(UploadedAt.AddSeconds(11));

            receipt.RecordExtraction(
                new ReceiptReading
                {
                    Merchant = merchantName is null
                        ? null
                        : ExtractedField<MerchantName>.Extracted(MerchantName.From(merchantName), 0.9m),
                },
                UploadedAt.AddSeconds(12));

            if (categorized is { } categoryId)
            {
                receipt.Categorize([], [], categoryId, UploadedAt.AddSeconds(13));
            }

            if (status is ReceiptStatus.Processing)
            {
                return new World(receipt);
            }

            if (status is ReceiptStatus.Failed)
            {
                receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(14));
                return new World(receipt);
            }

            receipt.CompleteExtraction(UploadedAt.AddSeconds(14));

            if (status is ReceiptStatus.Confirmed)
            {
                receipt.Confirm(UploadedAt.AddMinutes(3));
            }

            return new World(receipt);
        }

        public Task<Result<CategoryCorrectionOutcome>> HandleAsync(
            CategoryId categoryId,
            CancellationToken cancellationToken = default,
            ReceiptId? id = null,
            Guid? userId = null) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(
                    new CorrectReceiptCategory(
                        userId ?? Receipt.UserId,
                        id ?? Receipt.Id,
                        categoryId),
                    cancellationToken);
    }
}
