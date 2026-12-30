using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Insights;

public sealed record GetVatInsights(
    Guid UserId,
    DateOnly? From,
    DateOnly? To,
    bool BusinessOnly) : IRequest<Result<VatInsightsView>>;

public sealed record VatInsightsView(
    DateOnly From,
    DateOnly To,
    bool BusinessOnly,
    string? CurrencyCode,
    decimal TotalVat,
    decimal TipTotal,
    int ReceiptCount,
    int ReceiptsWithVat,
    int ReceiptsWithBreakdown,
    int ReceiptsWithVatButNoBreakdown,
    decimal UnbrokenTaxTotal,
    IReadOnlyList<VatRateBreakdown> Rates);

public sealed record VatRateBreakdown(
    decimal? Rate,
    decimal Amount,
    int ReceiptCount,
    int LineCount);
