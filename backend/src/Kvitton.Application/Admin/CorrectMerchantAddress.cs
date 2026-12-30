using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Admin;

public sealed record CorrectMerchantAddress(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    MerchantId MerchantId,
    string? Street,
    string? PostalCode,
    string? City,
    string? CountryCode) : IRequest<Result>;
