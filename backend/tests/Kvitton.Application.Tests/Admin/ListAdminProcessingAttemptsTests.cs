using Kvitton.Application.Admin;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class ListAdminProcessingAttemptsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_page_number_becomes_a_skip_and_the_filter_passes_straight_through()
    {
        var world = new World();
        var receipt = Guid.NewGuid();

        var result = await world.ListAsync(new ListAdminProcessingAttempts(
            ProcessingAttemptOutcome.ProviderError,
            receipt,
            FromUtc: Noon.AddDays(-7),
            ToUtc: Noon,
            ReceiptListOrder.OldestFirst,
            Page: 3,
            PageSize: 20));

        Assert.True(result.IsSuccess);

        var criteria = world.ReadModel.LastList!;
        Assert.Equal(ProcessingAttemptOutcome.ProviderError, criteria.Outcome);
        Assert.Equal(receipt, criteria.ReceiptId);
        Assert.Equal(Noon.AddDays(-7), criteria.FromUtc);
        Assert.Equal(Noon, criteria.ToUtc);
        Assert.Equal(ReceiptListOrder.OldestFirst, criteria.Order);
        Assert.Equal(40, criteria.Skip);
        Assert.Equal(20, criteria.Take);
    }

    [Fact]
    public async Task An_empty_page_is_an_answer_not_a_failure()
    {
        var world = new World();

        var result = await world.ListAsync(Query());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Attempts);
        Assert.Equal(0, result.Value.TotalCount);
        Assert.Null(result.Value.Summary.SuccessRatePercent);
        Assert.Equal(0, result.Value.Summary.WindowAttempts);
    }

    [Fact]
    public async Task The_success_rate_is_the_window_counts_with_quota_exhaustion_set_aside()
    {
        var world = new World
        {
            ReadModel =
            {
                Page = new AdminProcessingAttemptPage(
                    [Row(ProcessingAttemptOutcome.Succeeded)],
                    TotalCount: 1,
                    WindowOutcomeCounts:
                    [
                        new AdminProcessingAttemptOutcomeCount(ProcessingAttemptOutcome.Succeeded, 8),
                        new AdminProcessingAttemptOutcomeCount(ProcessingAttemptOutcome.ProviderError, 2),
                        new AdminProcessingAttemptOutcomeCount(ProcessingAttemptOutcome.QuotaExhausted, 5),
                    ]),
            },
        };

        var summary = (await world.ListAsync(Query())).Value.Summary;

        Assert.Equal(15, summary.WindowAttempts);
        Assert.Equal(8, summary.Succeeded);
        Assert.Equal(2, summary.TechnicalFailures);
        Assert.Equal(5, summary.QuotaExhausted);

        Assert.Equal(80.0m, summary.SuccessRatePercent);
    }

    [Fact]
    public async Task A_window_of_only_quota_exhaustion_has_no_rate()
    {
        var world = new World
        {
            ReadModel =
            {
                Page = new AdminProcessingAttemptPage(
                    [],
                    TotalCount: 0,
                    WindowOutcomeCounts:
                    [
                        new AdminProcessingAttemptOutcomeCount(ProcessingAttemptOutcome.QuotaExhausted, 4),
                    ]),
            },
        };

        var summary = (await world.ListAsync(Query())).Value.Summary;

        Assert.Equal(4, summary.WindowAttempts);
        Assert.Null(summary.SuccessRatePercent);
    }

    [Fact]
    public async Task A_page_size_over_the_ceiling_is_refused()
    {
        var world = new World();

        var result = await world.ListAsync(Query() with { PageSize = ListAdminProcessingAttempts.MaxPageSize + 1 });

        Assert.True(result.IsFailure);
        Assert.Null(world.ReadModel.LastList);
    }

    [Fact]
    public async Task An_inverted_window_is_refused()
    {
        var world = new World();

        var result = await world.ListAsync(
            Query() with { FromUtc = Noon, ToUtc = Noon.AddDays(-1) });

        Assert.True(result.IsFailure);
        Assert.Null(world.ReadModel.LastList);
    }

    private static ListAdminProcessingAttempts Query() => new(
        Outcome: null,
        ReceiptId: null,
        FromUtc: null,
        ToUtc: null,
        ReceiptListOrder.NewestFirst,
        Page: 1,
        PageSize: 25);

    private static AdminProcessingAttemptRow Row(ProcessingAttemptOutcome outcome) => new(
        ReceiptId.New(),
        AttemptNumber: 1,
        outcome,
        StartedAtUtc: Noon,
        FinishedAtUtc: Noon.AddSeconds(3),
        DurationMs: 3000,
        ProviderOperationId: "op-1",
        ErrorCode: outcome == ProcessingAttemptOutcome.Succeeded ? null : "ProviderError",
        QuotaReservationId: Guid.NewGuid());

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminProcessingAttemptReadModel>(ReadModel);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminProcessingAttemptReadModel ReadModel { get; } = new();

        public Task<Result<AdminProcessingLogView>> ListAsync(
            ListAdminProcessingAttempts query,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(query, cancellationToken);
    }
}
