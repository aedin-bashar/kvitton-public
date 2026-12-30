using Kvitton.Application.Common;

namespace Kvitton.Application.Receipts;

public static class ReceiptErrors
{
    public static Error FileTypeNotSupported { get; } = Error.From("receipt.file_type_not_supported");

    public static Error FileCorrupt { get; } = Error.From("receipt.file_corrupt");

    public static Error FileTooLarge { get; } = Error.From("receipt.file_too_large");

    public static Error DuplicateExact { get; } = Error.From("receipt.duplicate_exact");

    public static Error NotFound { get; } = Error.From("receipt.not_found");

    public static Error InvalidState { get; } = Error.From("receipt.invalid_state");
}
