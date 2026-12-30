namespace Kvitton.Domain.Receipts;

[Flags]
public enum ReceiptAnalysisIssues
{
    None = 0,
    MissingMerchant = 1,
    MissingDate = 2,
    MissingTotal = 4,
    LowConfidence = 8,
    InconsistentTotals = 16,
    ProviderWarning = 32,
}

public sealed record ReceiptReanalysis
{
    public const int CurrentRevision = 10;
    public const string CardPaymentSuffix = " Kontokort";
    public const string SloganPrefix = "Var attärsid";
    public const string AlternateSloganPrefix = "Var aftärsid";
    public const ReceiptAnalysisIssues MissingCoreFields = ReceiptAnalysisIssues.MissingMerchant
        | ReceiptAnalysisIssues.MissingDate | ReceiptAnalysisIssues.MissingTotal;

    public static bool CanRequestManually(ReceiptStatus status) =>
        status is ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed or ReceiptStatus.Failed;

    public bool Eligible { get; init; }
    public IReadOnlyList<string> Reasons { get; }
    public int AnalysisRevision { get; }
    public int TargetRevision => CurrentRevision;
    public DateTimeOffset? AnalyzedAtUtc { get; }

    public ReceiptReanalysis(ReceiptStatus status, int revision, int requestedRevision,
        bool protectedByUser, ReceiptAnalysisIssues issues, DateTimeOffset? analyzedAtUtc)
    {
        AnalysisRevision = revision;
        AnalyzedAtUtc = analyzedAtUtc;
        var relevant = issues & (MissingCoreFields | ReceiptAnalysisIssues.LowConfidence
            | ReceiptAnalysisIssues.InconsistentTotals | ReceiptAnalysisIssues.ProviderWarning);
        Reasons = Enum.GetValues<ReceiptAnalysisIssues>()
            .Where(value => value != ReceiptAnalysisIssues.None && relevant.HasFlag(value))
            .Select(value => value.ToString()).ToArray();
        Eligible = status == ReceiptStatus.NeedsReview && !protectedByUser
            && revision < CurrentRevision && requestedRevision < CurrentRevision && relevant != 0;
    }
}
