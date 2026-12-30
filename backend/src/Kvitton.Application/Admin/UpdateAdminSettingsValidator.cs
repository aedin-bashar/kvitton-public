using FluentValidation;

namespace Kvitton.Application.Admin;

internal sealed class UpdateAdminSettingsValidator : AbstractValidator<UpdateAdminSettings>
{
    public const int MaxBannerTextLength = 500;

    public UpdateAdminSettingsValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.AdminEmail).NotEmpty();

        RuleFor(command => command.SignupOpen).NotNull();

        RuleFor(command => command.DefaultUserMonthlyPages)
            .NotNull()
            .InclusiveBetween(1, 500);

        RuleFor(command => command.MaintenanceBannerText)
            .MaximumLength(MaxBannerTextLength);
    }
}
