using FluentValidation;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests;

public class ApplicationRegistrationTests
{
    [Fact]
    public void The_dispatcher_is_registered()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IDispatcher));
    }

    [Fact]
    public void The_dispatcher_is_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(IDispatcher));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void Both_behaviours_are_registered_for_every_request_shape()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptors = services
            .Where(candidate => candidate.ServiceType == typeof(IPipelineBehaviour<,>))
            .ToArray();

        Assert.Equal(2, descriptors.Length);
        Assert.All(descriptors, descriptor =>
            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime));
    }

    [Fact]
    public void Validation_is_the_outermost_behaviour()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var behaviours = services
            .Where(candidate => candidate.ServiceType == typeof(IPipelineBehaviour<,>))
            .Select(candidate => candidate.ImplementationType?.Name)
            .ToArray();

        Assert.Equal("ValidationBehaviour`2", behaviours[0]);
        Assert.Equal("QuotaPeriodRenewalBehaviour`2", behaviours[1]);
    }

    [Fact]
    public void The_scan_only_finds_internal_validators_because_it_is_told_to()
    {
        var assembly = typeof(EchoValidator).Assembly;

        var withInternals = AssemblyScanner
            .FindValidatorsInAssembly(assembly, includeInternalTypes: true)
            .Count();

        var withoutInternals = AssemblyScanner
            .FindValidatorsInAssembly(assembly, includeInternalTypes: false)
            .Count();

        Assert.True(withInternals > 0, "the fixtures in this assembly are validators");
        Assert.Equal(0, withoutInternals);
    }

    [Fact]
    public void Discovered_validators_are_scoped_and_come_from_the_application_assembly()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var validators = services
            .Where(descriptor =>
                descriptor.ServiceType.IsGenericType &&
                descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IValidator<>))
            .ToArray();

        Assert.NotEmpty(validators);

        Assert.All(validators, descriptor =>
        {
            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
            Assert.Equal(
                typeof(IDispatcher).Assembly,
                descriptor.ImplementationType?.Assembly);
        });
    }

    [Fact]
    public void The_upload_handler_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(
                IRequestHandler<UploadReceipt, Result<UploadReceiptOutcome>>));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_processing_handler_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(
                IRequestHandler<ProcessReceipt, Result<ReceiptProcessingResult>>));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_requeue_handler_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(
                IRequestHandler<RequeueWaitingReceipts, Result<RequeuedWaitingReceipts>>));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_stuck_receipt_recovery_handler_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(
                IRequestHandler<RecoverStuckReceipts, Result<RecoveredStuckReceipts>>));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_quota_period_calculator_is_registered_as_a_singleton()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(IQuotaPeriodCalculator));

        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.Equal(typeof(CalendarMonthQuotaPeriodCalculator), descriptor.ImplementationType);
    }

    [Fact]
    public void The_merchant_directory_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(IMerchantDirectory));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_category_classifier_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(ICategoryClassifier));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_category_rule_learner_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType == typeof(ICategoryRuleLearner));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_correct_receipt_category_handler_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType
                == typeof(IRequestHandler<CorrectReceiptCategory, Result<CategoryCorrectionOutcome>>));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void The_merchant_spending_handler_is_registered_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(
            services,
            candidate => candidate.ServiceType
                == typeof(IRequestHandler<GetMerchantSpending, Result<MerchantSpendingView>>));

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Theory]
    [InlineData(typeof(IRequestHandler<CreateCategory, Result<CategorySummary>>))]
    [InlineData(typeof(IRequestHandler<UpdateCategory, Result<CategorySummary>>))]
    [InlineData(typeof(IRequestHandler<ListCategoryRules, Result<IReadOnlyList<LearnedRuleRow>>>))]
    [InlineData(typeof(IRequestHandler<DeleteCategoryRule, Result>))]
    public void The_settings_category_handlers_are_registered_and_scoped(Type handlerService)
    {
        var services = new ServiceCollection();

        services.AddKvittonApplication();

        var descriptor = Assert.Single(services, candidate => candidate.ServiceType == handlerService);

        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }
}
