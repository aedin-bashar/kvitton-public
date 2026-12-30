using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class ResolveReceiptDuplicateTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 7, 27, 17, 42, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset DetectedAt = UploadedAt.AddSeconds(14);

    private static readonly DateTimeOffset DecidedAt = UploadedAt.AddMinutes(6);

    public static TheoryData<DuplicateResolution> BothAnswers =>
        [DuplicateResolution.KeptBoth, DuplicateResolution.Discarded];

    [Theory]
    [MemberData(nameof(BothAnswers))]
    public async Task A_pending_flag_takes_the_answer_and_the_instant(DuplicateResolution answer)
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync(answer);

        Assert.True(result.IsSuccess);

        var flag = Assert.Single(world.Flags.Added);

        Assert.Equal(answer, flag.Resolution);
        Assert.Equal(DecidedAt, flag.ResolvedAtUtc);

        Assert.Equal(world.Receipt.Id, flag.ReceiptId);
        Assert.Equal(world.Matched.Id, flag.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.Fuzzy, flag.Kind);
        Assert.Equal(DetectedAt, flag.DetectedAtUtc);

        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Discarding_records_a_decision_and_deletes_nothing()
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync(DuplicateResolution.Discarded);

        Assert.True(result.IsSuccess);

        Assert.Equal(2, world.Repository.Added.Count);
        Assert.Equal(ReceiptStatus.NeedsReview, world.Receipt.Status);
        Assert.Equal(ReceiptStatus.Confirmed, world.Matched.Status);
        Assert.Single(world.Flags.Added);
    }

    [Fact]
    public async Task Answering_leaves_both_receipts_exactly_as_they_were()
    {
        var world = World.WithAFlaggedReceipt();

        var before = world.Receipt.UpdatedAtUtc;
        var matchedBefore = world.Matched.UpdatedAtUtc;

        Assert.True((await world.ResolveAsync(DuplicateResolution.KeptBoth)).IsSuccess);

        Assert.Equal(before, world.Receipt.UpdatedAtUtc);
        Assert.Equal(matchedBefore, world.Matched.UpdatedAtUtc);
        Assert.Null(world.Receipt.ConfirmedAtUtc);
    }

    [Fact]
    public async Task A_receipt_can_be_confirmed_before_or_after_the_warning_is_answered()
    {
        var world = World.WithAFlaggedReceipt();

        world.Receipt.Confirm(UploadedAt.AddMinutes(1));

        var result = await world.ResolveAsync(DuplicateResolution.KeptBoth);

        Assert.True(result.IsSuccess);
        Assert.Equal(DuplicateResolution.KeptBoth, Assert.Single(world.Flags.Added).Resolution);
    }

    [Fact]
    public async Task Only_the_flag_that_was_named_is_answered()
    {
        var world = World.WithAFlaggedReceipt();

        var other = world.Flag(ReceiptId.New(), 0.75m);

        Assert.True((await world.ResolveAsync(DuplicateResolution.Discarded)).IsSuccess);

        Assert.Equal(
            DuplicateResolution.Pending,
            Assert.Single(world.Flags.Added, flag => flag.MatchedReceiptId == other).Resolution);
    }

    [Fact]
    public async Task A_pair_that_carries_no_flag_is_not_found()
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync(
            DuplicateResolution.KeptBoth,
            matchedReceiptId: ReceiptId.New());

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(DuplicateResolution.Pending, Assert.Single(world.Flags.Added).Resolution);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_receipt_that_is_not_the_caller_s_is_not_found()
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync(
            DuplicateResolution.KeptBoth,
            id: ReceiptId.New());

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_account_s_flag_cannot_be_answered()
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync(
            DuplicateResolution.Discarded,
            userId: Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(DuplicateResolution.Pending, Assert.Single(world.Flags.Added).Resolution);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Theory]
    [MemberData(nameof(BothAnswers))]
    public async Task A_flag_that_was_answered_already_cannot_be_answered_again(
        DuplicateResolution standing)
    {
        var world = World.WithAFlaggedReceipt(standing);

        var result = await world.ResolveAsync(DuplicateResolution.KeptBoth);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
        Assert.Equal(standing, Assert.Single(world.Flags.Added).Resolution);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_upload_override_s_own_row_is_already_answered()
    {
        var world = World.WithAFlaggedReceipt();

        world.Flags.Added.Clear();
        world.Flags.Added.Add(new NewDuplicateFlag(
            world.Receipt.Id,
            world.Matched.Id,
            DuplicateMatchKind.ExactHash,
            NewDuplicateFlag.ExactHashScore,
            UploadedAt,
            DuplicateResolution.KeptBoth,
            UploadedAt));

        var result = await world.ResolveAsync(DuplicateResolution.Discarded);

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
    }

    [Fact]
    public async Task Pending_is_not_an_answer()
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync(DuplicateResolution.Pending);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(DuplicateResolution.Pending, Assert.Single(world.Flags.Added).Resolution);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_resolution_that_is_not_one_of_the_three_is_refused()
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync((DuplicateResolution)9);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_request_with_no_caller_is_refused()
    {
        var world = World.WithAFlaggedReceipt();

        var result = await world.ResolveAsync(DuplicateResolution.KeptBoth, userId: Guid.Empty);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        private World(Receipt receipt, Receipt matched)
        {
            Receipt = receipt;
            Matched = matched;
            Repository = new FakeReceiptRepository();
            Repository.Added.Add(receipt);
            Repository.Added.Add(matched);
            UnitOfWork = new FakeUnitOfWork(Repository) { DuplicateFlags = Flags };

            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IReceiptRepository>(Repository);
            services.AddSingleton<IReceiptDuplicateFlagStore>(Flags);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(DecidedAt));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public Receipt Receipt { get; }

        public Receipt Matched { get; }

        public FakeReceiptRepository Repository { get; }

        public FakeReceiptDuplicateFlagStore Flags { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; }

        public static World WithAFlaggedReceipt(
            DuplicateResolution resolution = DuplicateResolution.Pending)
        {
            var owner = Guid.NewGuid();

            var matched = Reviewed(owner);

            matched.Confirm(UploadedAt.AddMinutes(1));

            var world = new World(Reviewed(owner), matched);

            world.Flag(matched.Id, 0.9m, resolution);

            return world;
        }

        public ReceiptId Flag(
            ReceiptId matchedReceiptId,
            decimal score,
            DuplicateResolution resolution = DuplicateResolution.Pending)
        {
            Flags.Added.Add(new NewDuplicateFlag(
                Receipt.Id,
                matchedReceiptId,
                DuplicateMatchKind.Fuzzy,
                score,
                DetectedAt,
                resolution,
                resolution is DuplicateResolution.Pending ? null : DetectedAt));

            return matchedReceiptId;
        }

        public Task<Result> ResolveAsync(
            DuplicateResolution resolution,
            ReceiptId? id = null,
            ReceiptId? matchedReceiptId = null,
            Guid? userId = null,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(
                    new ResolveReceiptDuplicate(
                        userId ?? Receipt.UserId,
                        id ?? Receipt.Id,
                        matchedReceiptId ?? Matched.Id,
                        resolution),
                    cancellationToken);

        private static Receipt Reviewed(Guid owner)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), owner, UploadedAt);

            receipt.Queue(UploadedAt.AddSeconds(1));
            receipt.BeginProcessing(UploadedAt.AddSeconds(11));

            receipt.RecordExtraction(
                new ReceiptReading
                {
                    Merchant = ExtractedField<MerchantName>.Extracted(
                        MerchantName.From("WILLY:S"),
                        0.971m),
                    Total = ExtractedField<Money>.Extracted(Money.From(742.50m, "SEK"), 0.99m),
                },
                UploadedAt.AddSeconds(12));

            receipt.CompleteExtraction(UploadedAt.AddSeconds(13));

            return receipt;
        }
    }
}
