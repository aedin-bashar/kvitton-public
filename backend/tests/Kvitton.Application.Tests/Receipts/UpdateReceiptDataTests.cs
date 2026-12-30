using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Merchants;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class UpdateReceiptDataTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 7, 25, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ReviewedAt = UploadedAt.AddMinutes(9);

    [Fact]
    public async Task A_correction_is_applied_and_committed()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections
        {
            Merchant = MerchantName.From("Willys Katrinelund"),
            CurrencyCode = "SEK",
            Total = 53.41m,
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(1, world.UnitOfWork.Saves);
        Assert.Equal("Willys Katrinelund", world.Receipt.Merchant!.Value.Value);
        Assert.Equal(Money.From(53.41m, "SEK"), world.Receipt.Total!.Value);
    }

    [Fact]
    public async Task The_instant_stamped_on_the_receipt_is_the_application_s_clock()
    {
        var world = World.WithReceiptInReview();

        await world.HandleAsync(new ReceiptCorrections());

        Assert.Equal(ReviewedAt, world.Receipt.UpdatedAtUtc);
    }

    [Fact]
    public async Task The_token_reaches_the_repository_and_the_commit()
    {
        using var cancellation = new CancellationTokenSource();
        var world = World.WithReceiptInReview();

        await world.HandleAsync(new ReceiptCorrections(), cancellation.Token);

        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    [Fact]
    public async Task A_receipt_that_is_not_there_is_not_found()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections(), id: ReceiptId.New());

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_account_s_receipt_answers_exactly_as_one_that_does_not_exist()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections(), userId: Guid.NewGuid());

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.WaitingForQuota)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task A_receipt_that_is_not_in_review_is_refused_as_a_result_and_not_as_a_throw(
        ReceiptStatus status)
    {
        var world = World.WithReceiptIn(status);

        var result = await world.HandleAsync(new ReceiptCorrections());

        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_line_id_the_receipt_does_not_have_is_the_same_refusal()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections
        {
            Items = [new ReceiptItemCorrection(Guid.NewGuid(), ReceiptItemValues.From("BANAN"))],
        });

        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_line_named_twice_is_the_same_refusal()
    {
        var world = World.WithReceiptInReview();
        var existing = world.Receipt.Items[0];

        var result = await world.HandleAsync(new ReceiptCorrections
        {
            Items =
            [
                new ReceiptItemCorrection(existing.Id, existing.Values),
                new ReceiptItemCorrection(existing.Id, existing.Values),
            ],
        });

        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_line_the_receipt_does_have_is_accepted()
    {
        var world = World.WithReceiptInReview();
        var existing = world.Receipt.Items[0];

        var result = await world.HandleAsync(new ReceiptCorrections
        {
            Items = [new ReceiptItemCorrection(existing.Id, ReceiptItemValues.From("BANAN EKO"))],
        });

        Assert.True(result.IsSuccess);
        Assert.Equal("BANAN EKO", Assert.Single(world.Receipt.Items).Description);
    }

    [Fact]
    public async Task A_corrected_merchant_is_resolved_and_the_receipt_is_refiled()
    {
        var world = World.WithFiledReceiptInReview();
        var wasFiledUnder = world.Receipt.MerchantId;

        await world.HandleAsync(new ReceiptCorrections
        {
            Merchant = MerchantName.From("ICA Maxi"),
        });

        var merchant = Assert.Single(
            world.Merchants.Added,
            candidate => candidate.CanonicalName is "ICA Maxi");

        Assert.Equal(merchant.Id, world.Receipt.MerchantId);
        Assert.NotEqual(wasFiledUnder, world.Receipt.MerchantId);
    }

    [Fact]
    public async Task A_corrected_merchant_that_is_already_in_the_directory_creates_no_second_row()
    {
        var world = World.WithFiledReceiptInReview();
        var existing = world.Merchants.Existing("ICA Maxi", UploadedAt.AddDays(-30));

        await world.HandleAsync(new ReceiptCorrections
        {
            Merchant = MerchantName.From("ica maxi"),
        });

        Assert.Equal(2, world.Merchants.Added.Count);
        Assert.Equal(existing.Id, world.Receipt.MerchantId);
    }

    [Fact]
    public async Task No_address_is_recorded_from_a_correction()
    {
        var world = World.WithReceiptInReview();

        await world.HandleAsync(new ReceiptCorrections
        {
            Merchant = MerchantName.From("ICA Maxi"),
        });

        var merchant = Assert.Single(
            world.Merchants.Added,
            candidate => candidate.CanonicalName is "ICA Maxi");

        Assert.Null(merchant.Address);
        Assert.Null(merchant.City);
        Assert.Null(merchant.Country);
    }

    [Fact]
    public async Task A_receipt_saved_with_its_merchant_unchanged_never_goes_to_the_directory()
    {
        var world = World.WithFiledReceiptInReview();
        var filedUnder = world.Receipt.MerchantId;

        await world.HandleAsync(new ReceiptCorrections
        {
            Merchant = world.Receipt.Merchant!.Value,
        });

        Assert.Empty(world.Merchants.LookedUp);
        Assert.Equal(filedUnder, world.Receipt.MerchantId);
    }

    [Fact]
    public async Task A_tidier_spelling_of_the_same_shop_is_not_a_second_lookup()
    {
        var world = World.WithFiledReceiptInReview();
        var filedUnder = world.Receipt.MerchantId;

        await world.HandleAsync(new ReceiptCorrections
        {
            Merchant = MerchantName.From("Willy:s"),
        });

        Assert.Empty(world.Merchants.LookedUp);
        Assert.Equal(filedUnder, world.Receipt.MerchantId);
    }

    [Fact]
    public async Task Clearing_the_merchant_leaves_the_receipt_filed_under_nothing()
    {
        var world = World.WithFiledReceiptInReview();

        await world.HandleAsync(new ReceiptCorrections());

        Assert.Null(world.Receipt.MerchantId);
        Assert.Empty(world.Merchants.LookedUp);
    }

    [Fact]
    public async Task A_receipt_read_before_the_directory_existed_is_filed_when_it_is_reviewed()
    {
        var world = World.WithReceiptInReview();

        Assert.Null(world.Receipt.MerchantId);

        await world.HandleAsync(new ReceiptCorrections
        {
            Merchant = world.Receipt.Merchant!.Value,
        });

        var merchant = Assert.Single(world.Merchants.Added);

        Assert.Equal("WILLY:S", merchant.CanonicalName);
        Assert.Equal(merchant.Id, world.Receipt.MerchantId);
    }

    [Fact]
    public async Task The_token_reaches_the_directory()
    {
        using var cancellation = new CancellationTokenSource();
        var world = World.WithReceiptInReview();

        await world.HandleAsync(
            new ReceiptCorrections { Merchant = MerchantName.From("ICA Maxi") },
            cancellation.Token);

        Assert.Equal(cancellation.Token, world.Merchants.LastToken);
    }

    [Fact]
    public async Task An_amount_needs_a_currency()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections { Total = 53.41m });

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_currency_with_no_amounts_is_allowed()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections { CurrencyCode = "SEK" });

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task More_lines_than_a_receipt_could_have_is_refused()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections
        {
            Items =
            [
                .. Enumerable
                    .Range(0, UpdateReceiptData.MaxItems + 1)
                    .Select(i => new ReceiptItemCorrection(null, ReceiptItemValues.From($"Rad {i}"))),
            ],
        });

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Exactly_as_many_lines_as_the_bound_allows_is_accepted()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections
        {
            Items =
            [
                .. Enumerable
                    .Range(0, UpdateReceiptData.MaxItems)
                    .Select(i => new ReceiptItemCorrection(null, ReceiptItemValues.From($"Rad {i}"))),
            ],
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(UpdateReceiptData.MaxItems, world.Receipt.Items.Count);
    }

    [Fact]
    public async Task A_list_holding_a_hole_where_a_line_should_be_is_refused()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections { Items = [null!] });

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_caller_with_no_identity_is_refused()
    {
        var world = World.WithReceiptInReview();

        var result = await world.HandleAsync(new ReceiptCorrections(), userId: Guid.Empty);

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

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
            services.AddSingleton<IMerchantRepository>(Merchants);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(ReviewedAt));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public Receipt Receipt { get; }

        public FakeReceiptRepository Repository { get; }

        public FakeMerchantRepository Merchants { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; }

        public static World WithReceiptInReview() => WithReceiptIn(ReceiptStatus.NeedsReview);

        public static World WithFiledReceiptInReview()
        {
            var world = WithReceiptInReview();

            world.Receipt.FileUnder(
                world.Merchants.Existing("WILLY:S", UploadedAt.AddDays(-30)),
                UploadedAt.AddSeconds(15));

            world.Merchants.LookedUp.Clear();

            return world;
        }

        public static World WithReceiptIn(ReceiptStatus status)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), Guid.NewGuid(), UploadedAt);

            if (status is ReceiptStatus.Uploaded)
            {
                return new World(receipt);
            }

            receipt.Queue(UploadedAt.AddSeconds(1));

            switch (status)
            {
                case ReceiptStatus.Queued:
                    return new World(receipt);

                case ReceiptStatus.WaitingForQuota:
                    receipt.WaitForQuota(
                        ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                        UploadedAt.AddSeconds(11),
                        null);
                    return new World(receipt);

                default:
                    receipt.BeginProcessing(UploadedAt.AddSeconds(11));
                    break;
            }

            receipt.RecordExtraction(
                new ReceiptReading
                {
                    Merchant = ExtractedField<MerchantName>.Extracted(
                        MerchantName.From("WILLY:S"),
                        0.971m),
                    Items = [new(ReceiptItemValues.From("BANAN", totalPrice: 14.90m), 0.94m)],
                },
                UploadedAt.AddSeconds(12));

            switch (status)
            {
                case ReceiptStatus.Processing:
                    return new World(receipt);

                case ReceiptStatus.Failed:
                    receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(14));
                    return new World(receipt);

                default:
                    receipt.CompleteExtraction(UploadedAt.AddSeconds(14));
                    break;
            }

            if (status is ReceiptStatus.Confirmed)
            {
                receipt.Confirm(UploadedAt.AddMinutes(3));
            }

            return new World(receipt);
        }

        public Task<Result> HandleAsync(
            ReceiptCorrections corrections,
            CancellationToken cancellationToken = default,
            ReceiptId? id = null,
            Guid? userId = null) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(
                    new UpdateReceiptData(
                        userId ?? Receipt.UserId,
                        id ?? Receipt.Id,
                        corrections),
                    cancellationToken);
    }
}
