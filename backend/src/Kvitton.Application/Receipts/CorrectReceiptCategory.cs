using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record CorrectReceiptCategory(
    Guid UserId,
    ReceiptId Id,
    CategoryId CategoryId) : IRequest<Result<CategoryCorrectionOutcome>>;

public sealed record CategoryCorrectionOutcome(bool RuleLearned);
