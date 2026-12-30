using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class DeleteReceiptTests
{
    private static readonly DateTimeOffset UploadedAt = new(2026, 9, 15, 9, 15, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ActedAt = UploadedAt.AddMinutes(9);

    public static TheoryData<ReceiptStatus> EveryStatus =>
        [.. Enum.GetValues<ReceiptStatus>()];

    [Fact]
    public async Task A_receipt_is_deleted_and_committed()
    {
        var world = World.WithReceiptIn(ReceiptStatus.NeedsReview);

        var result = await world.DeleteAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, world.UnitOfWork.Saves);
        Assert.NotNull(world.Receipt.DeletedAtUtc);
    }

    [Fact]
    public async Task The_instant_a_deletion_is_stamped_with_is_the_application_s_clock()
    {
        var world = World.WithReceiptIn(ReceiptStatus.NeedsReview);

        await world.DeleteAsync();

        Assert.Equal(ActedAt, world.Receipt.DeletedAtUtc);
        Assert.Equal(ActedAt, world.Receipt.UpdatedAtUtc);
    }

    [Fact]
    public async Task The_token_reaches_the_repository_and_the_commit_when_deleting()
    {
        using var cancellation = new CancellationTokenSource();
        var world = World.WithReceiptIn(ReceiptStatus.NeedsReview);

        await world.DeleteAsync(cancellation.Token);

        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    [Theory]
    [MemberData(nameof(EveryStatus))]
    public async Task A_receipt_can_be_deleted_from_any_status(ReceiptStatus status)
    {
        var world = World.WithReceiptIn(status);

        var result = await world.DeleteAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, world.UnitOfWork.Saves);
        Assert.Equal(status, world.Receipt.Status);
        Assert.NotNull(world.Receipt.DeletedAtUtc);
    }

    [Fact]
    public async Task A_receipt_that_is_not_there_is_not_found_when_deleting()
    {
        var world = World.WithReceiptIn(ReceiptStatus.NeedsReview);

        var result = await world.DeleteAsync(id: ReceiptId.New());

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Another_account_s_receipt_answers_exactly_as_one_that_does_not_exist_when_deleting()
    {
        var world = World.WithReceiptIn(ReceiptStatus.NeedsReview);

        var result = await world.DeleteAsync(userId: Guid.NewGuid());

        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Null(world.Receipt.DeletedAtUtc);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_caller_with_no_identity_cannot_delete()
    {
        var world = World.WithReceiptIn(ReceiptStatus.NeedsReview);

        var result = await world.DeleteAsync(userId: Guid.Empty);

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
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(ActedAt));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public Receipt Receipt { get; }

        public FakeReceiptRepository Repository { get; }

        public FakeUnitOfWork UnitOfWork { get; }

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
                        UploadedAt.AddSeconds(2),
                        null);
                    return new World(receipt);

                default:
                    receipt.BeginProcessing(UploadedAt.AddSeconds(2));
                    break;
            }

            if (status is ReceiptStatus.Processing)
            {
                return new World(receipt);
            }

            if (status is ReceiptStatus.Failed)
            {
                receipt.Fail(ReceiptFailureReason.ProviderError, UploadedAt.AddSeconds(3));
                return new World(receipt);
            }

            receipt.CompleteExtraction(UploadedAt.AddSeconds(3));

            if (status is ReceiptStatus.NeedsReview)
            {
                return new World(receipt);
            }

            receipt.Confirm(UploadedAt.AddSeconds(4));

            return new World(receipt);
        }

        public Task<Result> DeleteAsync(
            CancellationToken cancellationToken = default,
            ReceiptId? id = null,
            Guid? userId = null) =>
            SendAsync(
                new DeleteReceipt(userId ?? Receipt.UserId, id ?? Receipt.Id),
                cancellationToken);

        private Task<Result> SendAsync(IRequest<Result> request, CancellationToken cancellationToken) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, cancellationToken);
    }
}
