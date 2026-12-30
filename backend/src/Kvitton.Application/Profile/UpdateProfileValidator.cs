using FluentValidation;

namespace Kvitton.Application.Profile;

internal sealed class UpdateProfileValidator : AbstractValidator<UpdateProfile>
{
    internal const int TextMaxLength = 120;

    internal static readonly string[] SupportedLanguages = ["sv", "en"];

    public UpdateProfileValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();

        RuleFor(command => command.DisplayName)
            .MaximumLength(TextMaxLength)
            .When(command => command.DisplayName is not null);

        RuleFor(command => command.LanguageCode)
            .NotEmpty()
            .Must(code => SupportedLanguages.Contains(code, StringComparer.OrdinalIgnoreCase))
            .WithMessage("LanguageCode must be one of: sv, en.");

        RuleFor(command => command.CurrencyCode)
            .NotEmpty()
            .Matches("^[A-Za-z]{3}$")
            .WithMessage("CurrencyCode must be a three-letter ISO 4217 code.");

        RuleFor(command => command.HomeCity)
            .MaximumLength(TextMaxLength)
            .When(command => command.HomeCity is not null);
    }
}
