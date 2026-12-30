using Kvitton.Domain.Common;

namespace Kvitton.Domain.Quotas;

public sealed class QuotaLedgerException : DomainException
{
    public QuotaLedgerException(string message)
        : base(message)
    {
    }
}
