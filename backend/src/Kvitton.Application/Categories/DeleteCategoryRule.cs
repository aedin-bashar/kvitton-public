using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

public sealed record DeleteCategoryRule(Guid UserId, CategoryRuleId Id) : IRequest<Result>;
