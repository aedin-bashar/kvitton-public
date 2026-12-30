using Kvitton.Application.Common;

namespace Kvitton.Application.Admin;

public static class AdminErrors
{
    public static Error UserNotFound { get; } = Error.From("admin.user_not_found");

    public static Error ReceiptNotFound { get; } = Error.From("admin.receipt_not_found");

    public static Error MerchantNotFound { get; } = Error.From("admin.merchant_not_found");

    public static Error CannotTargetSelf { get; } = Error.From("admin.cannot_target_self");

    public static Error CategoryNotFound { get; } = Error.From("admin.category_not_found");

    public static Error RuleNotFound { get; } = Error.From("admin.rule_not_found");
}
