using Kvitton.Application.Common;

namespace Kvitton.Application.Warranties;

public static class WarrantyErrors
{
    public static Error NotFound { get; } = Error.From("warranty.not_found");
}
