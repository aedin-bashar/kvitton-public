using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Categories;

public sealed record ListCategoryRules(Guid UserId)
    : IRequest<Result<IReadOnlyList<LearnedRuleRow>>>;
