using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

public sealed record UpdateCategory(
    Guid UserId,
    CategoryId Id,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex,
    bool IsActive) : IRequest<Result<CategorySummary>>;
