using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class CorrectReceiptCategoryHandler
    : IRequestHandler<CorrectReceiptCategory, Result<CategoryCorrectionOutcome>>
{
    private readonly IReceiptRepository _receipts;
    private readonly ICategoryRepository _categories;
    private readonly ICategoryRuleLearner _learner;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public CorrectReceiptCategoryHandler(
        IReceiptRepository receipts,
        ICategoryRepository categories,
        ICategoryRuleLearner learner,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(learner);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _categories = categories;
        _learner = learner;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<CategoryCorrectionOutcome>> HandleAsync(
        CorrectReceiptCategory request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipt = await _receipts
            .FindAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (receipt is null)
        {
            return ReceiptErrors.NotFound;
        }

        if (receipt.Status is not (ReceiptStatus.NeedsReview or ReceiptStatus.Confirmed))
        {
            return ReceiptErrors.InvalidState;
        }

        var category = await _categories
            .FindAsync(request.CategoryId, cancellationToken)
            .ConfigureAwait(false);

        if (category is null)
        {
            return CategoryErrors.NotFound;
        }

        var now = _clock.UtcNow;
        var changed = receipt.CorrectCategory(request.CategoryId, now);

        var ruleLearned = false;

        if (changed && receipt.MerchantId is not null && receipt.Merchant is { } merchant)
        {
            await _learner
                .LearnAsync(request.UserId, request.CategoryId, merchant.Value.NormalisedKey, now, cancellationToken)
                .ConfigureAwait(false);

            ruleLearned = true;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new CategoryCorrectionOutcome(ruleLearned);
    }
}
