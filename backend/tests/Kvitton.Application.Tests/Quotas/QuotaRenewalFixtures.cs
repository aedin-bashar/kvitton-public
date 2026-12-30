using FluentValidation;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;

namespace Kvitton.Application.Tests.Quotas;

internal sealed class FakeQuotaPeriodRenewalService : IQuotaPeriodRenewalService
{
    private readonly CalendarMonthQuotaPeriodCalculator _calendar = new();

    public List<DateTimeOffset> Checks { get; } = [];

    public List<CancellationToken> Tokens { get; } = [];

    public QuotaPeriodRenewalOutcome Outcome { get; set; } = QuotaPeriodRenewalOutcome.AlreadyOpen;

    public Exception? Fails { get; set; }

    public Task<QuotaPeriodRenewal> EnsureCurrentPeriodAsync(
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        Checks.Add(nowUtc);
        Tokens.Add(cancellationToken);

        return Fails is not null
            ? Task.FromException<QuotaPeriodRenewal>(Fails)
            : Task.FromResult(new QuotaPeriodRenewal(Outcome, _calendar.PeriodKeyAt(nowUtc)));
    }
}

internal sealed record Marked : IRequest<Result<string>>, IRequiresCurrentQuotaPeriod;

internal sealed record Unmarked : IRequest<Result<string>>;

internal sealed class Answering<TRequest> : IRequestHandler<TRequest, Result<string>>
    where TRequest : IRequest<Result<string>>
{
    public int Calls { get; private set; }

    public Task<Result<string>> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        Calls++;

        return Task.FromResult(Result<string>.Success("klart"));
    }
}

internal sealed class RefusingMarkedValidator : AbstractValidator<Marked>
{
    public RefusingMarkedValidator() =>
        RuleFor(request => request).Must(_ => false).WithMessage("aldrig giltig");
}
