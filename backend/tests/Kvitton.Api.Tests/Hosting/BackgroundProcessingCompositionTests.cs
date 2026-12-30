using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Infrastructure.BackgroundProcessing;
using Kvitton.Infrastructure.Quotas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Kvitton.Api.Tests.Hosting;

public class BackgroundProcessingCompositionTests
{
    [Fact]
    public async Task The_composed_api_hosts_the_receipt_processing_worker()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        Assert.Single(
            harness.Services.GetServices<IHostedService>().OfType<ReceiptProcessingWorker>());
    }

    [Fact]
    public async Task The_composed_api_hosts_the_waiting_receipt_scheduler()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        Assert.Single(
            harness.Services.GetServices<IHostedService>().OfType<WaitingReceiptScheduler>());
    }

    [Fact]
    public async Task The_shipped_retry_cadence_is_the_specifications()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        var options = harness.Services
            .GetRequiredService<IOptions<ReceiptAnalysisQuotaOptions>>()
            .Value;

        Assert.Equal(15, options.RetryCheckIntervalMinutes);
    }

    [Fact]
    public async Task The_shipped_cadence_is_the_specifications()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        var options = harness.Services
            .GetRequiredService<IOptions<BackgroundProcessingOptions>>()
            .Value;

        Assert.Equal(10, options.ProcessingPollSeconds);
    }

    [Fact]
    public async Task The_composed_api_hosts_the_quota_renewal_worker()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        Assert.Single(
            harness.Services.GetServices<IHostedService>().OfType<QuotaRenewalWorker>());
    }

    [Fact]
    public async Task The_composed_api_hosts_the_stuck_receipt_recovery_worker()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        Assert.Single(
            harness.Services.GetServices<IHostedService>().OfType<StuckReceiptRecoveryWorker>());
    }

    [Fact]
    public async Task The_composed_api_hosts_the_warranty_reminder_worker()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        Assert.Single(
            harness.Services.GetServices<IHostedService>().OfType<WarrantyReminderWorker>());
    }

    [Fact]
    public async Task The_test_host_does_not_process_receipts()
    {
        await using var harness = await AuthApiHarness.StartAsync();

        var options = harness.Services
            .GetRequiredService<IOptions<BackgroundProcessingOptions>>()
            .Value;

        Assert.False(options.Enabled);
    }
}
