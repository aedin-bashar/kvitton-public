using Kvitton.Domain.Common;

namespace Kvitton.Domain.Receipts;

public sealed class CurrencyMismatchException : DomainException
{
    public CurrencyMismatchException(string leftCurrencyCode, string rightCurrencyCode)
        : base($"Cannot combine {leftCurrencyCode} and {rightCurrencyCode}: Kvitton has no exchange rates.")
    {
        LeftCurrencyCode = leftCurrencyCode;
        RightCurrencyCode = rightCurrencyCode;
    }

    public string LeftCurrencyCode { get; }

    public string RightCurrencyCode { get; }
}
