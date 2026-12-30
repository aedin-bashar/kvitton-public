namespace Kvitton.Domain.Quotas;

public enum QuotaReservationStatus : byte
{
    Reserved = 1,

    Completed = 2,

    Released = 3,

    Uncertain = 4,
}
