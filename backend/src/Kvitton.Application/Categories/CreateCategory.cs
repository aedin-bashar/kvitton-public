using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Categories;

public sealed record CreateCategory(
    Guid UserId,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex) : IRequest<Result<CategorySummary>>;
