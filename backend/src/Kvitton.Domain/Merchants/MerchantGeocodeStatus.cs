namespace Kvitton.Domain.Merchants;

public enum MerchantGeocodeStatus : byte
{
    NotAttempted = 0,

    Success = 1,

    NotFound = 2,

    Failed = 3,
}
