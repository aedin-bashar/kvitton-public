using FluentValidation;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Tests.Common.Messaging;

internal sealed record Echo(string Word) : IRequest<Result<string>>;

internal sealed record Nudge(int Times) : IRequest<Result>;

internal sealed class EchoHandler : IRequestHandler<Echo, Result<string>>
{
    public List<Echo> Calls { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public Task<Result<string>> HandleAsync(Echo request, CancellationToken cancellationToken)
    {
        Calls.Add(request);
        LastToken = cancellationToken;

        return Task.FromResult(Result<string>.Success(request.Word.ToUpperInvariant()));
    }
}

internal sealed record TwoFaced : IRequest<Result>, IRequest<Result<string>>;

internal sealed class TwoFacedPlainHandler : IRequestHandler<TwoFaced, Result>
{
    public int Calls { get; private set; }

    public Task<Result> HandleAsync(TwoFaced request, CancellationToken cancellationToken)
    {
        Calls++;

        return Task.FromResult(Result.Success());
    }
}

internal sealed class TwoFacedValueHandler : IRequestHandler<TwoFaced, Result<string>>
{
    public Task<Result<string>> HandleAsync(TwoFaced request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<string>.Success("två"));
}

internal sealed class NudgeHandler : IRequestHandler<Nudge, Result>
{
    public int Calls { get; private set; }

    public Task<Result> HandleAsync(Nudge request, CancellationToken cancellationToken)
    {
        Calls++;

        return Task.FromResult(Result.Success());
    }
}

internal sealed class TracingBehaviour(string name, List<string> trace)
    : IPipelineBehaviour<Echo, Result<string>>
{
    public async Task<Result<string>> HandleAsync(
        Echo request,
        RequestHandlerDelegate<Result<string>> next,
        CancellationToken cancellationToken)
    {
        trace.Add($"{name}:in");

        var result = await next(cancellationToken).ConfigureAwait(false);

        trace.Add($"{name}:out");

        return result;
    }
}

internal sealed class RefusingBehaviour(Error error) : IPipelineBehaviour<Echo, Result<string>>
{
    public Task<Result<string>> HandleAsync(
        Echo request,
        RequestHandlerDelegate<Result<string>> next,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result<string>.Failure(error));
}

internal sealed class EchoValidator : AbstractValidator<Echo>
{
    public EchoValidator() => RuleFor(echo => echo.Word).NotEmpty();
}

internal sealed class LongEchoValidator : AbstractValidator<Echo>
{
    public LongEchoValidator() => RuleFor(echo => echo.Word).Must(IsLongEnough);

    public int Calls { get; private set; }

    private bool IsLongEnough(string word)
    {
        Calls++;

        return word.Length > 3;
    }
}

internal sealed class NudgeValidator : AbstractValidator<Nudge>
{
    public NudgeValidator() => RuleFor(nudge => nudge.Times).GreaterThan(0);
}

internal sealed class TokenRecordingValidator : AbstractValidator<Echo>
{
    public TokenRecordingValidator() =>
        RuleFor(echo => echo.Word).MustAsync((_, token) =>
        {
            LastToken = token;

            return Task.FromResult(true);
        });

    public CancellationToken LastToken { get; private set; }
}
