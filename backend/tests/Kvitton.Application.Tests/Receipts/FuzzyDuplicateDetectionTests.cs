using Kvitton.Application.Common;
using Kvitton.Application.Merchants;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class FuzzyDuplicateDetectionTests
{
    private static readonly Guid Owner = Guid.Parse("2c5f1a44-0000-4000-8000-0000000005a1");

    private static readonly Guid Stranger = Guid.Parse("2c5f1a44-0000-4000-8000-0000000005a2");

    private static readonly DateTimeOffset Now = new(2026, 7, 28, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateOnly Bought = new(2026, 7, 27);

    private const decimal Paid = 742.50m;

    [Fact]
    public async Task The_search_is_built_from_the_receipt_that_was_just_read()
    {
        var world = new World();

        var receipt = world.Extracted();

        await world.DetectAsync(receipt);

        var search = world.Receipts.LastFuzzySearch;

        Assert.NotNull(search);
        Assert.Equal(Owner, search.UserId);
        Assert.Equal(receipt.Id, search.Excluding);
        Assert.Equal(receipt.MerchantId, search.MerchantId);
        Assert.Equal(Bought, search.TransactionDate);
        Assert.Equal(Paid, search.Total.Amount);
    }

    [Fact]
    public async Task The_search_carries_a_day_either_side_and_an_ore_either_way()
    {
        var world = new World();

        await world.DetectAsync(world.Extracted());

        var search = world.Receipts.LastFuzzySearch;

        Assert.NotNull(search);
        Assert.Equal(Bought.AddDays(-1), search.EarliestDate);
        Assert.Equal(Bought.AddDays(1), search.LatestDate);
        Assert.Equal(742.49m, search.LowestTotal);
        Assert.Equal(742.51m, search.HighestTotal);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task A_receipt_missing_any_of_the_three_facts_asks_nothing(
        bool withMerchant,
        bool withDate,
        bool withTotal)
    {
        var world = new World();

        var receipt = world.Extracted(
            withMerchant: withMerchant,
            withDate: withDate,
            withTotal: withTotal);

        var flagged = await world.DetectAsync(receipt);

        Assert.Empty(flagged);
        Assert.Null(world.Receipts.LastFuzzySearch);
        Assert.Empty(world.Flags.Added);
    }

    [Fact]
    public async Task A_receipt_named_but_not_filed_asks_nothing()
    {
        var world = new World();

        var receipt = world.Extracted(fileUnderMerchant: false);

        Assert.NotNull(receipt.Merchant);
        Assert.Null(receipt.MerchantId);

        Assert.Empty(await world.DetectAsync(receipt));
        Assert.Null(world.Receipts.LastFuzzySearch);
    }

    [Fact]
    public async Task Somebody_elses_identical_receipt_is_not_a_duplicate()
    {
        var world = new World();

        world.Candidate(Bought, Paid, owner: Stranger);

        Assert.Empty(await world.DetectAsync(world.Extracted()));
        Assert.Empty(world.Flags.Added);
    }

    [Fact]
    public async Task A_match_is_recorded_as_pending_and_nothing_else_happens_to_the_receipt()
    {
        var world = new World();

        var already = world.Candidate(Bought, Paid);
        var receipt = world.Extracted();

        var flagged = await world.DetectAsync(receipt);

        Assert.Equal(already, Assert.Single(flagged).MatchedReceiptId);

        var flag = Assert.Single(world.Flags.Added);

        Assert.Equal(receipt.Id, flag.ReceiptId);
        Assert.Equal(already, flag.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.Fuzzy, flag.Kind);
        Assert.Equal(DuplicateResolution.Pending, flag.Resolution);
        Assert.Equal(Now, flag.DetectedAtUtc);
        Assert.Null(flag.ResolvedAtUtc);

        Assert.Equal(ReceiptStatus.Processing, receipt.Status);
    }

    [Fact]
    public async Task Flags_are_staged_by_a_detector_that_cannot_commit()
    {
        var world = new World();

        world.Candidate(Bought, Paid);

        Assert.Null(world.Resolve<IUnitOfWork>());
        Assert.Single(await world.DetectAsync(world.Extracted()));
    }

    [Fact]
    public async Task Every_candidate_is_flagged_and_not_only_the_best_one()
    {
        var world = new World();

        var exact = world.Candidate(Bought, Paid);
        var aDayLate = world.Candidate(Bought.AddDays(1), Paid);

        var flagged = await world.DetectAsync(world.Extracted());

        Assert.Equal(2, flagged.Count);
        Assert.Equal(2, world.Flags.Added.Count);

        Assert.Equal(
            new[] { exact, aDayLate },
            flagged.Select(match => match.MatchedReceiptId).ToArray());
    }

    [Fact]
    public async Task A_receipt_that_matches_nothing_records_nothing_and_reads_no_flags()
    {
        var world = new World();

        Assert.Empty(await world.DetectAsync(world.Extracted()));

        Assert.Empty(world.Flags.Added);
        Assert.Empty(world.Flags.Reads);
    }

    [Fact]
    public async Task A_pair_the_exact_hash_layer_already_answered_is_left_alone()
    {
        var world = new World();

        var already = world.Candidate(Bought, Paid);
        var receipt = world.Extracted();

        world.Flags.Existing.Add((receipt.Id, already));

        Assert.Empty(await world.DetectAsync(receipt));
        Assert.Empty(world.Flags.Added);
    }

    [Fact]
    public async Task A_receipt_already_flagged_is_still_flagged_against_a_new_match()
    {
        var world = new World();

        var already = world.Candidate(Bought, Paid);
        var another = world.Candidate(Bought, Paid);
        var receipt = world.Extracted();

        world.Flags.Existing.Add((receipt.Id, already));

        var flagged = await world.DetectAsync(receipt);

        Assert.Equal(another, Assert.Single(flagged).MatchedReceiptId);
    }

    [Theory]
    [InlineData(0, 0, 9000)]
    [InlineData(0, 1, 8500)]
    [InlineData(1, 0, 7500)]
    [InlineData(-1, -1, 7000)]
    public async Task The_score_is_what_the_two_receipts_still_disagree_about(
        int days,
        int ore,
        int expectedTenThousandths)
    {
        var world = new World();

        world.Candidate(Bought.AddDays(days), Paid + (ore * 0.01m));

        var flagged = await world.DetectAsync(world.Extracted());

        var expected = expectedTenThousandths / 10_000m;

        Assert.Equal(expected, Assert.Single(flagged).Score);
        Assert.Equal(expected, Assert.Single(world.Flags.Added).Score);
    }

    [Fact]
    public async Task No_fuzzy_score_is_ever_the_exact_hash_score()
    {
        var world = new World();

        world.Candidate(Bought, Paid);

        var flagged = await world.DetectAsync(world.Extracted());

        Assert.True(Assert.Single(flagged).Score < NewDuplicateFlag.ExactHashScore);
    }

    [Fact]
    public async Task Every_score_fits_the_column_it_is_stored_in()
    {
        var world = new World();

        world.Candidate(Bought, Paid);
        world.Candidate(Bought.AddDays(1), Paid + 0.01m);

        await world.DetectAsync(world.Extracted());

        foreach (var flag in world.Flags.Added)
        {
            Assert.InRange(flag.Score, 0m, 1m);
            Assert.Equal(flag.Score, Math.Round(flag.Score, 4));
        }
    }

    [Fact]
    public async Task The_cancellation_token_is_threaded_through_both_reads()
    {
        var world = new World();

        world.Candidate(Bought, Paid);

        using var cancellation = new CancellationTokenSource();

        await world.DetectAsync(world.Extracted(), cancellation.Token);

        Assert.Equal(cancellation.Token, world.Receipts.LastFuzzyToken);
        Assert.Equal(cancellation.Token, Assert.Single(world.Flags.Reads).Token);
    }

    [Fact]
    public async Task A_receipt_is_required()
    {
        var world = new World();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => world.Detector.DetectAsync(null!, Now));
    }

    private sealed class World
    {
        private const string Shop = "WILLY:S";

        private readonly IServiceProvider _scope;

        private readonly Merchant _merchant;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IReceiptRepository>(Receipts);
            services.AddSingleton<IReceiptDuplicateFlagStore>(Flags);
            services.AddSingleton<IMerchantRepository>(Merchants);

            _scope = services
                .BuildServiceProvider(validateScopes: true)
                .CreateScope()
                .ServiceProvider;

            _merchant = Merchants.Existing(Shop, Now);
        }

        public FakeReceiptRepository Receipts { get; } = new();

        public FakeReceiptDuplicateFlagStore Flags { get; } = new();

        public FakeMerchantRepository Merchants { get; } = new();

        public IFuzzyDuplicateDetector Detector =>
            _scope.GetRequiredService<IFuzzyDuplicateDetector>();

        public T? Resolve<T>() => _scope.GetService<T>();

        public Receipt Extracted(
            bool withMerchant = true,
            bool withDate = true,
            bool withTotal = true,
            bool fileUnderMerchant = true)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), Owner, Now);

            receipt.Queue(Now);
            receipt.BeginProcessing(Now);

            receipt.RecordExtraction(
                new ReceiptReading
                {
                    Merchant = withMerchant
                        ? ExtractedField<MerchantName>.Extracted(MerchantName.From(Shop), 0.97m)
                        : null,
                    TransactionDate = withDate
                        ? ExtractedField<DateOnly>.Extracted(Bought, 0.98m)
                        : null,
                    Total = withTotal
                        ? ExtractedField<Money>.Extracted(Money.From(Paid, "SEK"), 0.99m)
                        : null,
                },
                Now);

            if (withMerchant && fileUnderMerchant)
            {
                receipt.FileUnder(_merchant, Now);
            }

            return receipt;
        }

        public ReceiptId Candidate(DateOnly date, decimal total, Guid? owner = null)
        {
            var id = ReceiptId.New();

            Receipts.FuzzyCandidates.Add((owner ?? Owner, new FuzzyDuplicateCandidate(id, date, total)));

            return id;
        }

        public Task<IReadOnlyList<FuzzyDuplicate>> DetectAsync(
            Receipt receipt,
            CancellationToken cancellationToken = default) =>
            Detector.DetectAsync(receipt, Now, cancellationToken);
    }
}
