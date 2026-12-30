using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Admin;

public sealed record MergeMerchants(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    MerchantId SurvivorId,
    MerchantId DuplicateId) : IRequest<Result<MerchantMergeOutcome>>;

public sealed record MerchantMergeOutcome(
    Guid SurvivorId,
    int ReceiptsRepointed,
    int RulesRepointed);
