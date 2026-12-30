using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Merchants;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Categories;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class GetReceiptTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab01");

    private static readonly Guid Stranger = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab02");

    private static readonly DateTimeOffset Uploaded = new(2026, 8, 4, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Current_confirmed_receipts_can_be_analyzed_again_after_processing_with_an_original()
    {
        var world = new World(enabled: true);
        var receipt = world.Store();
        receipt.Queue(Uploaded);
        receipt.BeginProcessing(Uploaded);
        receipt.RecordAnalysisMetadata(ReceiptReanalysis.CurrentRevision, false, Uploaded);
        receipt.CompleteExtraction(Uploaded);
        receipt.Confirm(Uploaded);

        async Task<bool> Offered() => (await world.GetAsync(receipt.Id)).Value.Reanalysis!.Eligible;
        Assert.True(await Offered());
        Assert.True(receipt.RequestReanalysis(Uploaded, manual: true));
        Assert.False(await Offered());
        receipt.BeginProcessing(Uploaded);
        Assert.False(await Offered());
        receipt.RecordAnalysisMetadata(ReceiptReanalysis.CurrentRevision, false, Uploaded);
        receipt.CompleteExtraction(Uploaded);
        Assert.True(await Offered());
        world.Receipts.HasImage = false;
        Assert.False(await Offered());
    }

    [Fact]
    public async Task A_failed_first_analysis_is_offered_again_only_with_an_original()
    {
        var world = new World(enabled: true);
        var receipt = world.Store();
        receipt.Queue(Uploaded);
        receipt.BeginProcessing(Uploaded);
        receipt.Fail(ReceiptFailureReason.InternalError, Uploaded);

        Assert.True((await world.GetAsync(receipt.Id)).Value.Reanalysis!.Eligible);
        world.Receipts.HasImage = false;
        Assert.False((await world.GetAsync(receipt.Id)).Value.Reanalysis!.Eligible);
    }

    [Fact]
    public async Task A_receipt_the_user_owns_comes_back()
    {
        var world = new World();

        var receipt = world.Store();

        var result = await world.GetAsync(receipt.Id);

        Assert.True(result.IsSuccess);

        Assert.Equal(receipt.Id, result.Value.Id);
        Assert.Equal(ReceiptStatus.Uploaded, result.Value.Status);
        Assert.Equal(Uploaded, result.Value.UploadedAtUtc);
        Assert.Equal(Uploaded, result.Value.UpdatedAtUtc);

        Assert.Null(result.Value.WaitingReason);
        Assert.Null(result.Value.FailureReason);
        Assert.Null(result.Value.WaitingSinceUtc);
        Assert.Null(result.Value.NextAutomaticRetryAtUtc);
        Assert.Null(result.Value.ConfirmedAtUtc);
    }

    [Fact]
    public async Task A_waiting_receipt_carries_why_and_until_when()
    {
        var world = new World();

        var retryAt = Uploaded.AddDays(20);

        var receipt = world.Store();

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.WaitForQuota(
            ReceiptWaitingReason.UserMonthlyCapReached,
            Uploaded.AddSeconds(2),
            retryAt);

        var result = await world.GetAsync(receipt.Id);

        Assert.Equal(ReceiptStatus.WaitingForQuota, result.Value.Status);
        Assert.Equal(ReceiptWaitingReason.UserMonthlyCapReached, result.Value.WaitingReason);
        Assert.Equal(Uploaded.AddSeconds(2), result.Value.WaitingSinceUtc);
        Assert.Equal(retryAt, result.Value.NextAutomaticRetryAtUtc);
    }

    [Fact]
    public async Task A_confirmed_receipt_carries_when_it_was_confirmed()
    {
        var world = new World();

        var receipt = world.Store();
        var confirmedAt = Uploaded.AddHours(2);

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(2));
        receipt.CompleteExtraction(Uploaded.AddSeconds(3));
        receipt.Confirm(confirmedAt);

        var result = await world.GetAsync(receipt.Id);

        Assert.Equal(ReceiptStatus.Confirmed, result.Value.Status);
        Assert.Equal(confirmedAt, result.Value.ConfirmedAtUtc);

        Assert.Equal(confirmedAt, result.Value.UpdatedAtUtc);
    }

    [Fact]
    public async Task A_failed_receipt_carries_what_went_wrong()
    {
        var world = new World();

        var receipt = world.Store();

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(2));
        receipt.Fail(ReceiptFailureReason.UnreadableImage, Uploaded.AddSeconds(3));

        var result = await world.GetAsync(receipt.Id);

        Assert.Equal(ReceiptFailureReason.UnreadableImage, result.Value.FailureReason);
    }

    [Fact]
    public async Task A_receipt_that_has_been_read_carries_the_value_the_confidence_and_the_text_it_came_from()
    {
        var world = new World();

        var receipt = world.Store();

        Read(receipt);

        var detail = (await world.GetAsync(receipt.Id)).Value;

        Assert.Equal("WILLY:S", detail.Merchant!.Value.Value);
        Assert.Equal(0.971m, detail.Merchant.Confidence);
        Assert.Equal("WILLY:S KATRINELUND", detail.Merchant.OriginalText);
        Assert.False(detail.Merchant.WasUserCorrected);

        Assert.Equal(new DateOnly(2026, 7, 25), detail.TransactionDate!.Value);
        Assert.Equal(0.983m, detail.TransactionDate.Confidence);

        Assert.Equal(new TimeOnly(11, 16), detail.TransactionTime!.Value);

        Assert.Equal(53.41m, detail.Total!.Value.Amount);
        Assert.Equal(0.979m, detail.Total.Confidence);
        Assert.Equal("53,41", detail.Total.OriginalText);

        Assert.Equal(3.03m, detail.TotalTax!.Value.Amount);
        Assert.Equal(0.965m, detail.TotalTax.Confidence);

        Assert.Equal("SEK", detail.CurrencyCode);
    }

    [Fact]
    public async Task A_field_nothing_read_is_absent_rather_than_a_field_holding_nothing()
    {
        var world = new World();

        var receipt = world.Store();

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m),
            },
            Uploaded.AddSeconds(3));

        var detail = (await world.GetAsync(receipt.Id)).Value;

        Assert.NotNull(detail.Total);

        Assert.Null(detail.Merchant);
        Assert.Null(detail.TransactionDate);
        Assert.Null(detail.TransactionTime);
        Assert.Null(detail.Subtotal);
        Assert.Null(detail.TotalTax);
        Assert.Null(detail.Tip);
        Assert.Empty(detail.Items);
    }

    [Fact]
    public async Task A_receipt_nothing_has_read_carries_no_fields_and_no_currency()
    {
        var world = new World();

        var detail = (await world.GetAsync(world.Store().Id)).Value;

        Assert.Null(detail.CurrencyCode);
        Assert.Null(detail.Merchant);
        Assert.Null(detail.Total);
        Assert.Empty(detail.Items);
    }

    [Fact]
    public async Task Whether_the_amounts_add_up_comes_back_with_the_receipt()
    {
        var world = new World();

        var receipt = world.Store();

        Read(receipt);

        var unread = (await world.GetAsync(receipt.Id)).Value;

        Assert.Equal(TotalsCheckStatus.NotCheckable, unread.TotalsCheck.Status);
        Assert.Null(unread.TotalsCheck.ExpectedTotal);

        receipt.CompleteExtraction(Uploaded.AddSeconds(4));
        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                CurrencyCode = "SEK",
                Subtotal = 50.38m,
                TotalTax = 3.03m,
                Total = 53.41m,
            },
            Uploaded.AddMinutes(5));

        var corrected = (await world.GetAsync(receipt.Id)).Value;

        Assert.Equal(TotalsCheckStatus.Consistent, corrected.TotalsCheck.Status);
        Assert.Equal(Money.From(53.41m, "SEK"), corrected.TotalsCheck.ExpectedTotal);
        Assert.Equal(Money.From(0m, "SEK"), corrected.TotalsCheck.Difference);
    }

    [Fact]
    public async Task A_receipt_nothing_has_read_still_answers_the_totals_check()
    {
        var world = new World();

        var detail = (await world.GetAsync(world.Store().Id)).Value;

        Assert.Equal(TotalsCheckStatus.NotCheckable, detail.TotalsCheck.Status);
        Assert.Null(detail.TotalsCheck.ExpectedTotal);
        Assert.Null(detail.TotalsCheck.Difference);
    }

    [Fact]
    public async Task A_corrected_field_says_so_and_still_carries_what_the_provider_read()
    {
        var world = new World();

        var receipt = world.Store();

        Read(receipt);

        receipt.CompleteExtraction(Uploaded.AddSeconds(4));
        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                Merchant = MerchantName.From("Willys Katrinelund"),
                TransactionDate = new DateOnly(2026, 7, 25),
                CurrencyCode = "SEK",
                Total = 53.41m,
            },
            Uploaded.AddMinutes(5));

        var detail = (await world.GetAsync(receipt.Id)).Value;

        Assert.True(detail.Merchant!.WasUserCorrected);
        Assert.Equal("Willys Katrinelund", detail.Merchant.Value.Value);

        Assert.Equal(0.971m, detail.Merchant.Confidence);
        Assert.Equal("WILLY:S KATRINELUND", detail.Merchant.OriginalText);

        Assert.False(detail.TransactionDate!.WasUserCorrected);
        Assert.False(detail.Total!.WasUserCorrected);
    }

    [Fact]
    public async Task The_lines_come_back_with_their_ids_their_confidence_and_their_position()
    {
        var world = new World();

        var receipt = world.Store();

        Read(receipt);

        var detail = (await world.GetAsync(receipt.Id)).Value;

        Assert.Equal(2, detail.Items.Count);

        Assert.Equal(receipt.Items[0].Id, detail.Items[0].Id);
        Assert.Equal("BANAN", detail.Items[0].Values.Description);
        Assert.Equal(14.90m, detail.Items[0].Values.TotalPrice);
        Assert.Equal(6.00m, detail.Items[0].Values.VatRate);
        Assert.Equal(0.94m, detail.Items[0].Confidence);
        Assert.Equal(0, detail.Items[0].SortOrder);
        Assert.False(detail.Items[0].WasUserCorrected);

        Assert.Equal("MJÖLK 1L", detail.Items[1].Values.Description);
        Assert.Equal(1, detail.Items[1].SortOrder);
    }

    [Fact]
    public async Task A_line_a_person_changed_says_so_and_keeps_the_id_it_had()
    {
        var world = new World();

        var receipt = world.Store();

        Read(receipt);

        var banan = receipt.Items[0].Id;

        receipt.CompleteExtraction(Uploaded.AddSeconds(4));

        receipt.UpdateExtractedData(
            new ReceiptCorrections
            {
                Items = [new ReceiptItemCorrection(banan, ReceiptItemValues.From("BANAN", totalPrice: 15.90m))],
            },
            Uploaded.AddMinutes(5));

        var detail = (await world.GetAsync(receipt.Id)).Value;

        var line = Assert.Single(detail.Items);

        Assert.Equal(banan, line.Id);
        Assert.Equal(15.90m, line.Values.TotalPrice);
        Assert.True(line.WasUserCorrected);
        Assert.Equal(0.94m, line.Confidence);
    }

    private static void Read(Receipt receipt)
    {
        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(2));
        receipt.RecordExtraction(
            new ReceiptReading
            {
                Merchant = ExtractedField<MerchantName>.Extracted(
                    MerchantName.From("WILLY:S"),
                    0.971m,
                    "WILLY:S KATRINELUND"),
                TransactionDate = ExtractedField<DateOnly>.Extracted(
                    new DateOnly(2026, 7, 25),
                    0.983m,
                    "2026-07-25"),
                TransactionTime = ExtractedField<TimeOnly>.Extracted(
                    new TimeOnly(11, 16),
                    0.912m,
                    "11:16"),
                TotalTax = ExtractedField<Money>.Extracted(Money.From(3.03m, "SEK"), 0.965m, "3,03"),
                Total = ExtractedField<Money>.Extracted(Money.From(53.41m, "SEK"), 0.979m, "53,41"),
                Items =
                [
                    new(ReceiptItemValues.From("BANAN", totalPrice: 14.90m, vatRate: 6.00m), 0.94m),
                    new(ReceiptItemValues.From("MJÖLK 1L", totalPrice: 38.51m, vatRate: 6.00m), 0.91m),
                ],
            },
            Uploaded.AddSeconds(3));
    }

    [Fact]
    public async Task The_ordinary_receipt_carries_no_duplicate_warnings()
    {
        var world = new World();

        var receipt = world.Store();

        var result = await world.GetAsync(receipt.Id);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Duplicates);
    }

    [Fact]
    public async Task A_flagged_receipt_answers_the_whole_row()
    {
        var world = new World();

        var receipt = world.Store();
        var matched = ReceiptId.New();

        world.Flag(receipt.Id, matched, 0.9m);

        var result = await world.GetAsync(receipt.Id);

        var duplicate = Assert.Single(result.Value.Duplicates);

        Assert.Equal(matched, duplicate.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.Fuzzy, duplicate.Kind);
        Assert.Equal(0.9m, duplicate.Score);
        Assert.Equal(Uploaded, duplicate.DetectedAtUtc);
        Assert.Equal(DuplicateResolution.Pending, duplicate.Resolution);
        Assert.Null(duplicate.ResolvedAtUtc);
    }

    [Fact]
    public async Task The_strongest_match_comes_first()
    {
        var world = new World();

        var receipt = world.Store();

        var weakest = ReceiptId.New();
        var strongest = ReceiptId.New();

        world.Flag(receipt.Id, weakest, 0.7m);
        world.Flag(receipt.Id, strongest, 0.9m);
        world.Flag(receipt.Id, ReceiptId.New(), 0.85m);

        var result = await world.GetAsync(receipt.Id);

        Assert.Equal(3, result.Value.Duplicates.Count);
        Assert.Equal(strongest, result.Value.Duplicates[0].MatchedReceiptId);
        Assert.Equal(weakest, result.Value.Duplicates[^1].MatchedReceiptId);
    }

    [Fact]
    public async Task An_answered_flag_travels_too()
    {
        var world = new World();

        var receipt = world.Store();
        var matched = ReceiptId.New();

        world.Flag(receipt.Id, matched, 0.75m, DuplicateResolution.KeptBoth);

        var result = await world.GetAsync(receipt.Id);

        var duplicate = Assert.Single(result.Value.Duplicates);

        Assert.Equal(DuplicateResolution.KeptBoth, duplicate.Resolution);
        Assert.Equal(Uploaded, duplicate.ResolvedAtUtc);
    }

    [Fact]
    public async Task A_receipt_reads_its_own_flags_and_not_the_next_one_s()
    {
        var world = new World();

        var receipt = world.Store();
        var other = world.Store();

        world.Flag(other.Id, ReceiptId.New(), 0.9m);

        var result = await world.GetAsync(receipt.Id);

        Assert.Empty(result.Value.Duplicates);
    }

    [Fact]
    public async Task Somebody_elses_receipt_is_not_even_asked_about()
    {
        var world = new World();

        var theirs = world.Store(Stranger);

        world.Flag(theirs.Id, ReceiptId.New(), 0.9m);

        var result = await world.GetAsync(theirs.Id);

        Assert.True(result.IsFailure);
        Assert.Empty(world.Flags.RowReads);
    }

    [Fact]
    public async Task A_categorised_receipt_carries_the_category_resolved_to_its_name_and_colour()
    {
        var world = new World();

        world.Categories.Categories.Add(Ovrigt());

        var receipt = world.Store();

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(2));

        receipt.Categorize([], [], null, Uploaded.AddSeconds(3));

        var detail = (await world.GetAsync(receipt.Id)).Value;

        Assert.NotNull(detail.Category);
        Assert.Equal(Category.FallbackId.Value, detail.Category!.Id);
        Assert.Equal("ovrigt", detail.Category.Key);
        Assert.Equal("Övrigt", detail.Category.NameSv);
        Assert.Equal("Other", detail.Category.NameEn);
        Assert.Equal("#94a3b8", detail.Category.ColorHex);
    }

    [Fact]
    public async Task A_receipt_the_chain_has_not_reached_carries_no_category()
    {
        var world = new World();

        world.Categories.Categories.Add(Ovrigt());

        var detail = (await world.GetAsync(world.Store().Id)).Value;

        Assert.Null(detail.Category);
    }

    [Fact]
    public async Task A_category_the_row_is_gone_for_comes_back_as_no_category()
    {
        var world = new World();

        var receipt = world.Store();

        receipt.Queue(Uploaded.AddSeconds(1));
        receipt.BeginProcessing(Uploaded.AddSeconds(2));
        receipt.Categorize([], [], null, Uploaded.AddSeconds(3));

        var result = await world.GetAsync(receipt.Id);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Category);
    }

    [Fact]
    public async Task A_filed_receipt_carries_the_id_of_the_shop_it_is_filed_under()
    {
        var world = new World();

        var receipt = world.Store();

        Read(receipt);

        var merchant = Merchant.FirstSeen(MerchantName.From("WILLY:S"), Uploaded);
        receipt.FileUnder(merchant, Uploaded.AddSeconds(4));

        var detail = (await world.GetAsync(receipt.Id)).Value;

        Assert.Equal(merchant.Id.Value, detail.MerchantId);
    }

    [Fact]
    public async Task A_receipt_filed_under_no_shop_carries_no_merchant_id()
    {
        var world = new World();

        var receipt = world.Store();

        Read(receipt);

        var detail = (await world.GetAsync(receipt.Id)).Value;

        Assert.NotNull(detail.Merchant);
        Assert.Null(detail.MerchantId);
    }

    [Fact]
    public async Task The_resolved_address_is_only_read_for_an_owned_receipt()
    {
        var world = new World();
        var receipt = world.Store();
        Read(receipt);
        var merchant = world.Merchants.Existing("WILLY:S", Uploaded);
        merchant.DescribeAddress("Testgatan 2", "123 45", "Teststad", null);
        receipt.FileUnder(merchant, Uploaded.AddSeconds(4));
        var detail = (await world.GetAsync(receipt.Id)).Value;
        Assert.Equal("Testgatan 2, 123 45, Teststad", detail.MerchantAddress);
        Assert.Equal(merchant.Id, Assert.Single(Assert.Single(world.Merchants.ListedIds)));
        world.Merchants.ListedIds.Clear();
        var theirs = world.Store(Stranger);
        Read(theirs);
        theirs.FileUnder(merchant, Uploaded.AddSeconds(4));
        Assert.True((await world.GetAsync(theirs.Id)).IsFailure);
        Assert.Empty(world.Merchants.ListedIds);
    }

    private static Category Ovrigt() => Category.CreateSystem(
        new CategoryId(Category.FallbackId.Value),
        "ovrigt",
        "Övrigt",
        "Other",
        "more-horizontal",
        "#94a3b8",
        16);

    [Fact]
    public async Task A_receipt_that_does_not_exist_is_not_found()
    {
        var world = new World();

        var result = await world.GetAsync(ReceiptId.New());

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task Somebody_elses_receipt_is_not_found_in_exactly_the_same_way()
    {
        var world = new World();

        var theirs = world.Store(Stranger);

        var result = await world.GetAsync(theirs.Id);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var receipt = world.Store();

        var result = await world.SendAsync(new GetReceipt(Guid.Empty, receipt.Id));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World(bool enabled = false)
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton(new ReceiptReanalysisAvailability(enabled));

            services.AddSingleton<IReceiptRepository>(Receipts);
            services.AddSingleton<IReceiptDuplicateFlagStore>(Flags);
            services.AddSingleton<ICategoryRepository>(Categories);
            services.AddSingleton<IMerchantRepository>(Merchants);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeReceiptRepository Receipts { get; } = new();

        public FakeReceiptDuplicateFlagStore Flags { get; } = new();

        public FakeCategoryRepository Categories { get; } = new();
        public FakeMerchantRepository Merchants { get; } = new();

        public void Flag(
            ReceiptId receiptId,
            ReceiptId matchedReceiptId,
            decimal score,
            DuplicateResolution resolution = DuplicateResolution.Pending) =>
            Flags.Added.Add(new NewDuplicateFlag(
                receiptId,
                matchedReceiptId,
                DuplicateMatchKind.Fuzzy,
                score,
                Uploaded,
                resolution,
                resolution is DuplicateResolution.Pending ? null : Uploaded));

        public Receipt Store(Guid? userId = null)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), userId ?? Owner, Uploaded);

            Receipts.Add(receipt);

            return receipt;
        }

        public Task<Result<ReceiptDetail>> GetAsync(
            ReceiptId id,
            CancellationToken cancellationToken = default) =>
            SendAsync(new GetReceipt(Owner, id), cancellationToken);

        public Task<Result<ReceiptDetail>> SendAsync(
            GetReceipt query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
