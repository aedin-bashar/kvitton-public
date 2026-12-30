using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class RequeueWaitingReceiptsTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ce01");

    private static readonly Guid Stranger = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ce02");

    private static readonly DateTimeOffset Now = new(2026, 8, 6, 9, 30, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset NextRenewal = new(2026, 9, 1, 0, 15, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_capped_receipt_comes_back_long_before_its_retry_date()
    {
        var world = new World();

        var receipt = world.Waiting(ReceiptWaitingReason.UserMonthlyCapReached, retryAt: NextRenewal);

        var result = await world.RequeueAsync();

        Assert.Equal(1, result.Value.Count);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
        Assert.Null(receipt.WaitingReason);
        Assert.Null(receipt.NextAutomaticRetryAtUtc);
    }

    [Fact]
    public async Task A_receipt_waiting_on_the_provider_comes_back_although_it_has_no_date()
    {
        var world = new World();

        var receipt = world.Waiting(ReceiptWaitingReason.ProviderUnavailable, retryAt: null);

        var result = await world.RequeueAsync();

        Assert.Equal(1, result.Value.Count);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
    }

    [Fact]
    public async Task A_receipt_waiting_on_the_month_stays_put()
    {
        var world = new World();

        var receipt = world.Waiting(
            ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            retryAt: NextRenewal);

        var result = await world.RequeueAsync();

        Assert.Equal(0, result.Value.Count);
        Assert.Equal(ReceiptStatus.WaitingForQuota, receipt.Status);
        Assert.Equal(ReceiptWaitingReason.MonthlyFreeQuotaExhausted, receipt.WaitingReason);

        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_receipt_waiting_on_the_month_comes_back_when_the_month_has_turned_over()
    {
        var world = new World();

        var receipt = world.Waiting(
            ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
            retryAt: NextRenewal);

        world.Clock.UtcNow = NextRenewal.AddMinutes(1);

        var result = await world.RequeueAsync();

        Assert.Equal(1, result.Value.Count);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    [InlineData(ReceiptStatus.Failed)]
    public async Task Receipts_in_any_other_state_are_not_touched(ReceiptStatus status)
    {
        var world = new World();

        var receipt = world.At(status);

        var result = await world.RequeueAsync();

        Assert.Equal(0, result.Value.Count);
        Assert.Equal(status, receipt.Status);
    }

    [Fact]
    public async Task The_longest_wait_comes_back_first_across_accounts()
    {
        var world = new World();

        var recent = world.Waiting(
            ReceiptWaitingReason.UserMonthlyCapReached,
            retryAt: NextRenewal,
            waitingSince: Now.AddHours(-1));

        var patient = world.Waiting(
            ReceiptWaitingReason.UserMonthlyCapReached,
            retryAt: NextRenewal,
            waitingSince: Now.AddMonths(-1),
            owner: Stranger);

        await world.RequeueAsync(limit: 1);

        Assert.Equal(ReceiptStatus.Queued, patient.Status);
        Assert.Equal(ReceiptStatus.WaitingForQuota, recent.Status);
    }

    [Fact]
    public async Task A_bounced_receipt_keeps_its_place_in_the_wait()
    {
        var world = new World();

        var receipt = world.Waiting(
            ReceiptWaitingReason.UserMonthlyCapReached,
            retryAt: NextRenewal,
            waitingSince: Now.AddMonths(-1));

        var startedWaiting = receipt.WaitingSinceUtc;

        await world.RequeueAsync();

        receipt.WaitForQuota(ReceiptWaitingReason.UserMonthlyCapReached, Now, NextRenewal);

        Assert.Equal(startedWaiting, receipt.WaitingSinceUtc);
    }

    [Fact]
    public async Task A_pass_asks_for_the_two_resolvable_reasons_at_one_instant()
    {
        var world = new World();

        await world.RequeueAsync();

        var (reasons, dueAt, limit) = Assert.Single(world.Receipts.Requeueable);

        Assert.Equal(
            [ReceiptWaitingReason.UserMonthlyCapReached, ReceiptWaitingReason.ProviderUnavailable],
            reasons);

        Assert.Equal(Now, dueAt);
        Assert.Equal(100, limit);
    }

    [Fact]
    public async Task Three_due_receipts_are_one_commit()
    {
        var world = new World();

        world.Waiting(ReceiptWaitingReason.UserMonthlyCapReached, retryAt: NextRenewal);
        world.Waiting(ReceiptWaitingReason.ProviderUnavailable, retryAt: null);
        world.Waiting(ReceiptWaitingReason.UserMonthlyCapReached, retryAt: NextRenewal);

        var result = await world.RequeueAsync();

        Assert.Equal(3, result.Value.Count);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_empty_pass_writes_nothing()
    {
        var world = new World();

        var result = await world.RequeueAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.Count);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task The_whole_pass_is_stamped_with_one_instant()
    {
        var world = new World();

        var first = world.Waiting(ReceiptWaitingReason.UserMonthlyCapReached, retryAt: NextRenewal);
        var second = world.Waiting(ReceiptWaitingReason.ProviderUnavailable, retryAt: null);

        await world.RequeueAsync();

        Assert.Equal(Now, first.UpdatedAtUtc);
        Assert.Equal(Now, second.UpdatedAtUtc);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_read_and_the_save()
    {
        var world = new World();

        world.Waiting(ReceiptWaitingReason.UserMonthlyCapReached, retryAt: NextRenewal);

        using var cancellation = new CancellationTokenSource();

        await world.RequeueAsync(cancellationToken: cancellation.Token);

        Assert.Equal(cancellation.Token, world.Receipts.LastRequeueableToken);
        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            UnitOfWork = new FakeUnitOfWork(Receipts);

            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton<IReceiptRepository>(Receipts);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(Clock);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeReceiptRepository Receipts { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; }

        public FakeClock Clock { get; } = new(Now);

        public Receipt Waiting(
            ReceiptWaitingReason reason,
            DateTimeOffset? retryAt,
            DateTimeOffset? waitingSince = null,
            Guid? owner = null)
        {
            var started = waitingSince ?? Now;

            var receipt = Receipt.Upload(ReceiptId.New(), owner ?? Owner, started);

            receipt.Queue(started);
            receipt.WaitForQuota(reason, started, retryAt);

            Receipts.Added.Add(receipt);

            return receipt;
        }

        public Receipt At(ReceiptStatus status)
        {
            var receipt = Receipt.Upload(ReceiptId.New(), Owner, Now);

            switch (status)
            {
                case ReceiptStatus.Uploaded:
                    break;

                case ReceiptStatus.Queued:
                    receipt.Queue(Now);
                    break;

                case ReceiptStatus.Processing:
                    receipt.Queue(Now);
                    receipt.BeginProcessing(Now);
                    break;

                case ReceiptStatus.Failed:
                    receipt.Queue(Now);
                    receipt.BeginProcessing(Now);
                    receipt.Fail(ReceiptFailureReason.ProviderError, Now);
                    break;

                default:
                    receipt.Queue(Now);
                    receipt.BeginProcessing(Now);
                    receipt.CompleteExtraction(Now);

                    if (status is ReceiptStatus.Confirmed)
                    {
                        receipt.Confirm(Now);
                    }

                    break;
            }

            Receipts.Added.Add(receipt);

            return receipt;
        }

        public async Task<Result<RequeuedWaitingReceipts>> RequeueAsync(
            int? limit = null,
            CancellationToken cancellationToken = default)
        {
            Receipts.RequeueableLimit = limit;

            return await _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(new RequeueWaitingReceipts(), cancellationToken);
        }
    }
}
