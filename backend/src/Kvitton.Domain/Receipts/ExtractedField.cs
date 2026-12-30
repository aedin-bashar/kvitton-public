namespace Kvitton.Domain.Receipts;

public sealed record ExtractedField<T>
    where T : notnull
{
    private ExtractedField(T value, decimal? confidence, string? originalText, bool wasUserCorrected)
    {
        Value = value;
        Confidence = confidence;
        OriginalText = originalText;
        WasUserCorrected = wasUserCorrected;
    }

    public T Value { get; }

    public decimal? Confidence { get; }

    public string? OriginalText { get; }

    public bool WasUserCorrected { get; }

    public static ExtractedField<T> Extracted(
        T value,
        decimal? confidence = null,
        string? originalText = null)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (confidence is < 0m or > 1m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(confidence),
                confidence,
                "A confidence is a fraction from 0 to 1, as the provider reports it.");
        }

        return new ExtractedField<T>(value, confidence, originalText, wasUserCorrected: false);
    }

    public static ExtractedField<T> EnteredByUser(T value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return new ExtractedField<T>(value, confidence: null, originalText: null, wasUserCorrected: true);
    }

    public static ExtractedField<T> Restore(
        T value,
        decimal? confidence,
        string? originalText,
        bool wasUserCorrected)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (confidence is < 0m or > 1m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(confidence),
                confidence,
                "A confidence is a fraction from 0 to 1, as the provider reports it.");
        }

        return new ExtractedField<T>(value, confidence, originalText, wasUserCorrected);
    }

    public ExtractedField<T> CorrectedTo(T value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return EqualityComparer<T>.Default.Equals(Value, value)
            ? this
            : new ExtractedField<T>(value, Confidence, OriginalText, wasUserCorrected: true);
    }
}
