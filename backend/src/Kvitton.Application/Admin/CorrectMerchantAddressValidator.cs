using FluentValidation;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Admin;

internal sealed class CorrectMerchantAddressValidator : AbstractValidator<CorrectMerchantAddress>
{
    public CorrectMerchantAddressValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();

        RuleFor(command => command)
            .Must(command =>
                !string.IsNullOrWhiteSpace(command.Street)
                || !string.IsNullOrWhiteSpace(command.PostalCode)
                || !string.IsNullOrWhiteSpace(command.City))
            .WithMessage(
                "An address correction must set a street, a postal code or a city.");

        RuleFor(command => command.Street)
            .MaximumLength(Merchant.AddressMaxLength)
            .When(command => command.Street is not null);

        RuleFor(command => command.PostalCode)
            .MaximumLength(Merchant.PostalCodeMaxLength)
            .When(command => command.PostalCode is not null);

        RuleFor(command => command.City)
            .MaximumLength(Merchant.CityMaxLength)
            .When(command => command.City is not null);

        RuleFor(command => command.CountryCode)
            .Must(value => CountryCode.TryFrom(value, out _))
            .When(command => !string.IsNullOrWhiteSpace(command.CountryCode))
            .WithMessage("countryCode is not an ISO 3166-1 code Kvitton recognises.");
    }
}
