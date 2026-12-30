using Kvitton.Application.Common;

namespace Kvitton.Application.Merchants;

public static class MerchantErrors
{
    public static Error NotFound { get; } = Error.From("merchant.not_found");
}
