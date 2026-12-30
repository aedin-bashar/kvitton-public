using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.Quotas;

public sealed class ReceiptAnalysisQuotaOptions
{
    public const string SectionName = "ReceiptAnalysisQuota";

    [Range(1, 500)]
    public int MonthlyPageLimit { get; set; } = 500;

    [Range(1, 500)]
    public int DefaultUserMonthlyPages { get; set; } = 25;

    [Range(1, 1440)]
    public int RetryCheckIntervalMinutes { get; set; } = 15;

    // Page limits exist for Azure's free tier. The local DocumentAI service has none, so the
    // ledger still records pages but never makes a receipt wait.
    public bool EnforceLimits { get; set; } = true;
}
