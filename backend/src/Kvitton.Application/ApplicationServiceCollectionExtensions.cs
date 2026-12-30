using FluentValidation;
using Kvitton.Application.Admin;
using Kvitton.Application.Budgets;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Export;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Privacy;
using Kvitton.Application.Profile;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Reminders;
using Kvitton.Application.Retention;
using Kvitton.Application.Returns;
using Kvitton.Application.Search;
using Kvitton.Application.Warranties;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddKvittonApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IDispatcher, Dispatcher>();

        services.AddScoped(typeof(IPipelineBehaviour<,>), typeof(ValidationBehaviour<,>));

        services.AddScoped(typeof(IPipelineBehaviour<,>), typeof(QuotaPeriodRenewalBehaviour<,>));

        services.AddValidatorsFromAssemblyContaining<IDispatcher>(
            lifetime: ServiceLifetime.Scoped,
            includeInternalTypes: true);

        services.AddSingleton(new ReceiptReanalysisAvailability(false));
        services.AddScoped<IRequestHandler<ReanalyzeReceipt, Result>, ReanalyzeReceiptHandler>();

        services.AddScoped<
            IRequestHandler<UploadReceipt, Result<UploadReceiptOutcome>>,
            UploadReceiptHandler>();

        services.AddScoped<
            IRequestHandler<ListReceipts, Result<ReceiptListPage>>,
            ListReceiptsHandler>();

        services.AddScoped<
            IRequestHandler<GetReceipt, Result<ReceiptDetail>>,
            GetReceiptHandler>();

        services.AddScoped<
            IRequestHandler<UpdateReceiptData, Result>,
            UpdateReceiptDataHandler>();

        services.AddScoped<
            IRequestHandler<DeleteReceipt, Result>,
            DeleteReceiptHandler>();

        services.AddScoped<
            IRequestHandler<ResolveReceiptDuplicate, Result>,
            ResolveReceiptDuplicateHandler>();

        services.AddScoped<
            IRequestHandler<CorrectReceiptCategory, Result<CategoryCorrectionOutcome>>,
            CorrectReceiptCategoryHandler>();

        services.AddScoped<
            IRequestHandler<ClearReceiptLocations, Result<ClearedReceiptLocations>>,
            ClearReceiptLocationsHandler>();

        services.AddScoped<
            IRequestHandler<ListCategories, Result<IReadOnlyList<CategorySummary>>>,
            ListCategoriesHandler>();

        services.AddScoped<
            IRequestHandler<CreateCategory, Result<CategorySummary>>,
            CreateCategoryHandler>();

        services.AddScoped<
            IRequestHandler<UpdateCategory, Result<CategorySummary>>,
            UpdateCategoryHandler>();

        services.AddScoped<
            IRequestHandler<ListCategoryRules, Result<IReadOnlyList<LearnedRuleRow>>>,
            ListCategoryRulesHandler>();

        services.AddScoped<
            IRequestHandler<DeleteCategoryRule, Result>,
            DeleteCategoryRuleHandler>();

        services.AddScoped<
            IRequestHandler<ListBudgets, Result<IReadOnlyList<BudgetView>>>,
            ListBudgetsHandler>();

        services.AddScoped<
            IRequestHandler<CreateBudget, Result<BudgetView>>,
            CreateBudgetHandler>();

        services.AddScoped<
            IRequestHandler<UpdateBudget, Result<BudgetView>>,
            UpdateBudgetHandler>();

        services.AddScoped<
            IRequestHandler<DeleteBudget, Result>,
            DeleteBudgetHandler>();

        services.AddScoped<
            IRequestHandler<ListWarranties, Result<IReadOnlyList<WarrantyView>>>,
            ListWarrantiesHandler>();

        services.AddScoped<
            IRequestHandler<CreateWarranty, Result<WarrantyView>>,
            CreateWarrantyHandler>();

        services.AddScoped<
            IRequestHandler<UpdateWarranty, Result<WarrantyView>>,
            UpdateWarrantyHandler>();

        services.AddScoped<
            IRequestHandler<DeleteWarranty, Result>,
            DeleteWarrantyHandler>();

        services.AddScoped<
            IRequestHandler<ListOpenReturns, Result<IReadOnlyList<OpenReturnView>>>,
            ListOpenReturnsHandler>();

        services.AddScoped<
            IRequestHandler<ExportReceiptsCsv, Result<ReceiptCsvExport>>,
            ExportReceiptsCsvHandler>();

        services.AddScoped<
            IRequestHandler<ExportReceiptsXlsx, Result<ReceiptXlsxExport>>,
            ExportReceiptsXlsxHandler>();

        services.AddScoped<
            IRequestHandler<ExportReceiptsPdf, Result<ReceiptPdfExport>>,
            ExportReceiptsPdfHandler>();

        services.AddScoped<
            IRequestHandler<ExportReceiptsArchive, Result<ReceiptArchiveExport>>,
            ExportReceiptsArchiveHandler>();

        services.AddScoped<
            IRequestHandler<ExportMyData, Result<MyDataArchive>>,
            ExportMyDataHandler>();

        services.AddScoped<
            IRequestHandler<EraseMyAccount, Result<AccountErasureReport>>,
            EraseMyAccountHandler>();

        services.AddScoped<
            IRequestHandler<GetMerchantSpending, Result<MerchantSpendingView>>,
            GetMerchantSpendingHandler>();

        services.AddScoped<
            IRequestHandler<GetSpendingSummary, Result<SpendingSummaryView>>,
            GetSpendingSummaryHandler>();

        services.AddScoped<
            IRequestHandler<GetSpendingTrend, Result<SpendingTrendView>>,
            GetSpendingTrendHandler>();

        services.AddScoped<
            IRequestHandler<GetSpendingByCategory, Result<CategoryBreakdownView>>,
            GetSpendingByCategoryHandler>();

        services.AddScoped<
            IRequestHandler<GetSpendingByMerchant, Result<MerchantBreakdownView>>,
            GetSpendingByMerchantHandler>();

        services.AddScoped<
            IRequestHandler<GetTopItems, Result<ItemBreakdownView>>,
            GetTopItemsHandler>();

        services.AddScoped<
            IRequestHandler<GetItemPriceHistory, Result<ItemPriceHistoryView>>,
            GetItemPriceHistoryHandler>();

        services.AddScoped<
            IRequestHandler<GetVatInsights, Result<VatInsightsView>>,
            GetVatInsightsHandler>();

        services.AddScoped<
            IRequestHandler<GetPlacesInsights, Result<PlacesInsightsView>>,
            GetPlacesInsightsHandler>();

        services.AddScoped<
            IRequestHandler<GetTrips, Result<TripsInsightsView>>,
            GetTripsHandler>();

        services.AddScoped<
            IRequestHandler<GetCalendar, Result<CalendarInsightsView>>,
            GetCalendarHandler>();

        services.AddScoped<
            IRequestHandler<GetForecast, Result<ForecastView>>,
            GetForecastHandler>();

        services.AddScoped<
            IRequestHandler<SearchReceipts, Result<SearchResults>>,
            SearchReceiptsHandler>();

        services.AddScoped<
            IRequestHandler<GetProfile, Result<ProfileView>>,
            GetProfileHandler>();

        services.AddScoped<
            IRequestHandler<UpdateProfile, Result<ProfileView>>,
            UpdateProfileHandler>();

        services.AddScoped<IHomeLocationReader, HomeLocationReader>();

        services.AddScoped<
            IRequestHandler<ProcessReceipt, Result<ReceiptProcessingResult>>,
            ProcessReceiptHandler>();

        services.AddScoped<
            IRequestHandler<RequeueWaitingReceipts, Result<RequeuedWaitingReceipts>>,
            RequeueWaitingReceiptsHandler>();

        services.AddScoped<
            IRequestHandler<RecoverStuckReceipts, Result<RecoveredStuckReceipts>>,
            RecoverStuckReceiptsHandler>();

        services.AddScoped<
            IRequestHandler<SendExpiryReminders, Result<ExpiryRemindersSent>>,
            SendExpiryRemindersHandler>();

        services.AddScoped<
            IRequestHandler<GeocodePendingMerchants, Result<GeocodedMerchants>>,
            GeocodePendingMerchantsHandler>();

        services.AddScoped<
            IRequestHandler<PurgeExpiredData, Result<PurgedExpiredData>>,
            PurgeExpiredDataHandler>();


        services.AddScoped<
            IRequestHandler<GetAdminDashboard, Result<AdminDashboardView>>,
            GetAdminDashboardHandler>();

        services.AddScoped<
            IRequestHandler<ListAdminUsers, Result<AdminUserPage>>,
            ListAdminUsersHandler>();

        services.AddScoped<
            IRequestHandler<GetAdminUser, Result<AdminUserDetail>>,
            GetAdminUserHandler>();

        services.AddScoped<
            IRequestHandler<SetUserQuotaCap, Result<AdminUserQuota>>,
            SetUserQuotaCapHandler>();

        services.AddScoped<
            IRequestHandler<GrantUserBonusPages, Result<AdminUserQuota>>,
            GrantUserBonusPagesHandler>();

        services.AddScoped<IRequestHandler<LockUser, Result>, LockUserHandler>();
        services.AddScoped<IRequestHandler<UnlockUser, Result>, UnlockUserHandler>();
        services.AddScoped<IRequestHandler<SetUserRoles, Result>, SetUserRolesHandler>();
        services.AddScoped<IRequestHandler<DeleteUser, Result>, DeleteUserHandler>();

        services.AddScoped<
            IRequestHandler<ListAdminReceipts, Result<AdminReceiptPage>>,
            ListAdminReceiptsHandler>();

        services.AddScoped<IRequestHandler<RequeueReceipt, Result>, RequeueReceiptHandler>();

        services.AddScoped<
            IRequestHandler<ListAdminProcessingAttempts, Result<AdminProcessingLogView>>,
            ListAdminProcessingAttemptsHandler>();

        services.AddScoped<
            IRequestHandler<ListAdminMerchants, Result<AdminMerchantPage>>,
            ListAdminMerchantsHandler>();

        services.AddScoped<
            IRequestHandler<CorrectMerchantAddress, Result>,
            CorrectMerchantAddressHandler>();

        services.AddScoped<
            IRequestHandler<MergeMerchants, Result<MerchantMergeOutcome>>,
            MergeMerchantsHandler>();

        services.AddScoped<
            IRequestHandler<ListAdminCategories, Result<IReadOnlyList<AdminCategorySummary>>>,
            ListAdminCategoriesHandler>();

        services.AddScoped<
            IRequestHandler<UpdateAdminCategory, Result<AdminCategorySummary>>,
            UpdateAdminCategoryHandler>();

        services.AddScoped<
            IRequestHandler<ListAdminCategoryRules, Result<AdminCategoryRulePage>>,
            ListAdminCategoryRulesHandler>();

        services.AddScoped<
            IRequestHandler<CreateAdminCategoryRule, Result<AdminCategoryRuleSummary>>,
            CreateAdminCategoryRuleHandler>();

        services.AddScoped<
            IRequestHandler<UpdateAdminCategoryRule, Result<AdminCategoryRuleSummary>>,
            UpdateAdminCategoryRuleHandler>();

        services.AddScoped<
            IRequestHandler<DeleteAdminCategoryRule, Result>,
            DeleteAdminCategoryRuleHandler>();

        services.AddScoped<
            IRequestHandler<GetAdminHealth, Result<AdminHealthView>>,
            GetAdminHealthHandler>();

        services.AddScoped<
            IRequestHandler<GetAdminSettings, Result<AdminSettings>>,
            GetAdminSettingsHandler>();

        services.AddScoped<
            IRequestHandler<UpdateAdminSettings, Result<AdminSettings>>,
            UpdateAdminSettingsHandler>();

        services.AddScoped<
            IRequestHandler<SendAdminTestEmail, Result<AdminTestEmailOutcome>>,
            SendAdminTestEmailHandler>();

        services.AddScoped<
            IRequestHandler<GetAdminQuota, Result<AdminQuotaView>>,
            GetAdminQuotaHandler>();

        services.AddScoped<
            IRequestHandler<GetAdminAudit, Result<AdminAuditPage>>,
            GetAdminAuditHandler>();

        services.AddSingleton<IQuotaPeriodCalculator, CalendarMonthQuotaPeriodCalculator>();

        services.AddScoped<IMerchantDirectory, MerchantDirectory>();

        services.AddScoped<IFuzzyDuplicateDetector, FuzzyDuplicateDetector>();

        services.AddScoped<ICategoryClassifier, CategoryClassifier>();
        services.AddScoped<ICategoryRefreshService, CategoryRefreshService>();

        services.AddScoped<ICategoryRuleLearner, CategoryRuleLearner>();

        return services;
    }
}
