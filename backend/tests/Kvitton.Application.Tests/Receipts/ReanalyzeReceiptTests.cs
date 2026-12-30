using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class ReanalyzeReceiptTests
{
    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    public async Task Ownership_provider_and_concurrent_commit_are_enforced(bool owned, bool enabled, bool commit, bool hasImage)
    {
        var now = DateTimeOffset.UtcNow;
        var owner = Guid.NewGuid();
        var receipt = Receipt.Upload(ReceiptId.New(), owner, now);
        receipt.Queue(now);
        receipt.BeginProcessing(now);
        receipt.RecordExtraction(new ReceiptReading(), now);
        receipt.RecordAnalysisMetadata(ReceiptReanalysis.CurrentRevision, false, now);
        receipt.CompleteExtraction(now);
        var repository = new FakeReceiptRepository { HasImage = hasImage };
        repository.Add(receipt);
        var unit = new Committer(commit);
        var clock = new FakeClock(now);
        var services = new ServiceCollection();
        services.AddKvittonApplication();
        services.AddSingleton<IReceiptRepository>(repository);
        services.AddSingleton<IMerchantRepository>(new FakeMerchantRepository());
        services.AddSingleton<IUnitOfWork>(unit);
        services.AddSingleton<IClock>(clock);
        services.AddSingleton(new ReceiptReanalysisAvailability(enabled));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>()
            .SendAsync(new ReanalyzeReceipt(owned ? owner : Guid.NewGuid(), receipt.Id), CancellationToken.None);
        Assert.Equal(owned && hasImage && enabled && commit, result.IsSuccess);
        if (!owned)
        {
            Assert.Equal(ReceiptErrors.NotFound, result.Error);
        }

        if (owned && (!hasImage || !enabled || !commit))
        {
            Assert.Equal(ReceiptErrors.InvalidState, result.Error);
        }

        Assert.Equal(owned && hasImage && enabled ? 1 : 0, unit.Calls);
    }
    private sealed class Committer(bool commit) : IUnitOfWork
    {
        public int Calls { get; private set; }
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken = default)
        { Calls++; return Task.FromResult(commit); }
    }
}
