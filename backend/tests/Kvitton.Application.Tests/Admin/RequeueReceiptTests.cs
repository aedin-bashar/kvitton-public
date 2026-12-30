using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Budgets;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Admin;

public class RequeueReceiptTests
{
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly Guid Owner = Guid.Parse("b0000000-0000-4000-8000-000000000002");
    private static readonly DateTimeOffset Now = new(2026, 9, 17, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_unknown_id_is_admin_receipt_not_found_and_nothing_is_saved()
    {
        var world = new World();

        var result = await world.RequeueAsync(Command(ReceiptId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(AdminErrors.ReceiptNotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    [Fact]
    public async Task A_failed_receipt_goes_back_to_the_queue_and_the_audit_row_names_the_state_it_left()
    {
        var world = new World();
        var receipt = world.Seed(ReceiptAt(ReceiptStatus.Failed));

        var result = await world.RequeueAsync(Command(receipt.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
        Assert.Null(receipt.FailureReason);
        Assert.Equal(1, world.UnitOfWork.Saves);

        var entry = Assert.Single(world.AuditLog.Entries);
        Assert.Equal("admin.receipt.requeued", entry.Action);
        Assert.Equal("Receipt", entry.TargetType);
        Assert.Equal(receipt.Id.ToString(), entry.TargetId);
        Assert.Equal(Admin, entry.ActorUserId);
        Assert.Equal("chefen@kvitton.test", entry.ActorEmail);
        Assert.Equal("203.0.113.1", entry.IpAddress);
        Assert.Equal(Now, entry.OccurredAtUtc);
        Assert.Contains("Failed", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_waiting_receipt_goes_back_to_the_queue_and_keeps_its_place_in_the_wait()
    {
        var world = new World();
        var receipt = world.Seed(ReceiptAt(ReceiptStatus.WaitingForQuota));
        var waitingSince = receipt.WaitingSinceUtc;

        var result = await world.RequeueAsync(Command(receipt.Id));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
        Assert.Null(receipt.WaitingReason);
        Assert.Equal(waitingSince, receipt.WaitingSinceUtc);
        Assert.Equal(1, world.UnitOfWork.Saves);
        Assert.Single(world.AuditLog.Entries);
    }

    [Theory]
    [InlineData(ReceiptStatus.Uploaded)]
    [InlineData(ReceiptStatus.Queued)]
    [InlineData(ReceiptStatus.Processing)]
    [InlineData(ReceiptStatus.NeedsReview)]
    [InlineData(ReceiptStatus.Confirmed)]
    public async Task Any_other_state_is_receipt_invalid_state_and_nothing_is_saved(ReceiptStatus status)
    {
        var world = new World();
        var receipt = world.Seed(ReceiptAt(status));

        var result = await world.RequeueAsync(Command(receipt.Id));

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
        Assert.Equal(status, receipt.Status);
        Assert.Equal(0, world.UnitOfWork.Saves);
        Assert.Empty(world.AuditLog.Entries);
    }

    private static RequeueReceipt Command(ReceiptId receiptId) =>
        new(Admin, "chefen@kvitton.test", "203.0.113.1", receiptId);

    private static Receipt ReceiptAt(ReceiptStatus status)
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

            case ReceiptStatus.WaitingForQuota:
                receipt.Queue(Now);
                receipt.WaitForQuota(
                    ReceiptWaitingReason.MonthlyFreeQuotaExhausted,
                    Now,
                    Now.AddDays(14));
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

        return receipt;
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IAdminReceiptStore>(Receipts);
            services.AddSingleton<IAuditLog>(AuditLog);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeAdminReceiptStore Receipts { get; } = new();

        public FakeAuditLog AuditLog { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Receipt Seed(Receipt receipt) => Receipts.Seed(receipt);

        public Task<Result> RequeueAsync(
            RequeueReceipt command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
