namespace Kvitton.Application.Admin;

public interface IWorkerHeartbeatRegistry
{
    public DateTimeOffset StartedAtUtc { get; }

    public void Record(string worker, bool succeeded);

    public IReadOnlyList<WorkerHeartbeat> Snapshot();
}

public sealed record WorkerHeartbeat(string Worker, DateTimeOffset LastRunAtUtc, bool LastRunSucceeded);

public static class WorkerNames
{
    public const string ReceiptProcessing = "ReceiptProcessing";

    public const string WaitingReceiptScheduler = "WaitingReceiptScheduler";

    public const string QuotaRenewal = "QuotaRenewal";

    public const string StuckReceiptRecovery = "StuckReceiptRecovery";

    public const string MerchantGeocoding = "MerchantGeocoding";

    public const string WarrantyReminder = "WarrantyReminder";

    public const string RetentionCleanup = "RetentionCleanup";

    public const string CategoryRefresh = "CategoryRefresh";

    public static IReadOnlyList<string> All { get; } =
    [
        ReceiptProcessing,
        WaitingReceiptScheduler,
        QuotaRenewal,
        StuckReceiptRecovery,
        MerchantGeocoding,
        WarrantyReminder,
        RetentionCleanup,
        CategoryRefresh,
    ];
}
