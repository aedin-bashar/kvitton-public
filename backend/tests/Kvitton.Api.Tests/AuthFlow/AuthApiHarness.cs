using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Kvitton.Api.Hosting;
using Kvitton.Application.Admin;
using Kvitton.Application.Audit;
using Kvitton.Application.Budgets;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Email;
using Kvitton.Application.Export;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Identity;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Privacy;
using Kvitton.Application.Profile;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Returns;
using Kvitton.Application.Search;
using Kvitton.Application.Warranties;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Kvitton.Api.Tests.AuthFlow;

internal sealed class AuthApiHarness : IAsyncDisposable
{
    private const string UnusableConnectionString =
        "Server=this-test-host-has-no-database;Database=None;" +
        "Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=1";

    private const string TestSigningKey = "kvitton-api-tests-signing-key-0123456789"; // gitleaks:allow

    private const string TestUserAgent = "Kvitton.Api.Tests/1.0 (endpoint suite)";

    public const string TestIssuer = "https://kvitton.tests";

    public const string TestAudience = "kvitton-tests";

    public const string CallerAddress = "203.0.113.42";

    private readonly WebApplication _app;

    private AuthApiHarness(
        WebApplication app,
        HttpClient client,
        HttpClient clientWithoutCookies,
        CookieContainer cookies,
        FakeAccountDirectory accounts,
        FakeIdentityService identity,
        FakeRefreshTokenService refreshTokens,
        FakeEmailVerificationSender verificationEmails,
        FakePasswordResetSender resetEmails,
        FakeReceiptRepository receipts,
        FakeReceiptImageStore receiptImages,
        FakeReceiptDuplicateFlagStore duplicateFlags,
        FakeUnitOfWork unitOfWork,
        FakeQuotaPeriodRenewalService quotaRenewal,
        FakeMerchantRepository merchants,
        FakeCategoryRepository categories,
        FakeCategoryRuleRepository categoryRules,
        FakeCategoryRuleReadModel learnedRules,
        FakeBudgetRepository budgets,
        FakeWarrantyRepository warranties,
        FakeOpenReturnsReadModel openReturns,
        FakeReceiptExportReadModel receiptExport,
        FakeMerchantInsightsReadModel merchantInsights,
        FakeSpendingInsightsReadModel spendingInsights,
        FakeItemInsightsReadModel itemInsights,
        FakeVatInsightsReadModel vatInsights,
        FakePlacesInsightsReadModel placesInsights,
        FakeSearchReadModel searchReadModel,
        FakeUserProfileStore profiles,
        FakeGeocoder geocoder,
        FakeAccountEraser accountEraser,
        FakeAdminDashboardReadModel adminDashboard,
        FakeAdminUserReadModel adminUsers,
        FakeUserQuotaUsageStore adminUserQuota,
        FakeAdminQuotaReadModel adminQuota,
        FakeAdminReceiptReadModel adminReceipts,
        FakeAdminReceiptStore adminReceiptStore,
        FakeAdminProcessingAttemptReadModel adminProcessingAttempts,
        FakeAdminMerchantReadModel adminMerchants,
        FakeAdminMerchantStore adminMerchantStore,
        FakeAdminCategoryReadModel adminCategories,
        FakeAdminCategoryStore adminCategoryStore,
        FakeAdminCategoryRuleReadModel adminCategoryRules,
        FakeAdminCategoryRuleStore adminCategoryRuleStore,
        FakeAdminHealthReadModel adminHealth,
        FakeAdminSettingsStore adminSettings,
        FakeAuditLog auditLog,
        FakeAdminAuditReadModel adminAudit,
        FakeEmailSender emailSender)
    {
        _app = app;
        Client = client;
        ClientWithoutCookies = clientWithoutCookies;
        Cookies = cookies;
        Accounts = accounts;
        Identity = identity;
        RefreshTokens = refreshTokens;
        VerificationEmails = verificationEmails;
        ResetEmails = resetEmails;
        Receipts = receipts;
        ReceiptImages = receiptImages;
        DuplicateFlags = duplicateFlags;
        UnitOfWork = unitOfWork;
        QuotaRenewal = quotaRenewal;
        Merchants = merchants;
        Categories = categories;
        CategoryRules = categoryRules;
        LearnedRules = learnedRules;
        Budgets = budgets;
        Warranties = warranties;
        OpenReturns = openReturns;
        ReceiptExport = receiptExport;
        MerchantInsights = merchantInsights;
        SpendingInsights = spendingInsights;
        ItemInsights = itemInsights;
        VatInsights = vatInsights;
        PlacesInsights = placesInsights;
        Search = searchReadModel;
        Profiles = profiles;
        Geocoder = geocoder;
        AccountEraser = accountEraser;
        AdminDashboard = adminDashboard;
        AdminUsers = adminUsers;
        AdminUserQuota = adminUserQuota;
        AdminQuota = adminQuota;
        AdminReceipts = adminReceipts;
        AdminReceiptStore = adminReceiptStore;
        AdminProcessingAttempts = adminProcessingAttempts;
        AdminMerchants = adminMerchants;
        AdminMerchantStore = adminMerchantStore;
        AdminCategories = adminCategories;
        AdminCategoryStore = adminCategoryStore;
        AdminCategoryRules = adminCategoryRules;
        AdminCategoryRuleStore = adminCategoryRuleStore;
        AdminHealth = adminHealth;
        AdminSettings = adminSettings;
        AuditLog = auditLog;
        AdminAudit = adminAudit;
        EmailSender = emailSender;
    }

    public HttpClient Client { get; }

    public HttpClient ClientWithoutCookies { get; }

    public CookieContainer Cookies { get; }

    public FakeAccountDirectory Accounts { get; }

    public FakeIdentityService Identity { get; }

    public FakeRefreshTokenService RefreshTokens { get; }

    public FakeEmailVerificationSender VerificationEmails { get; }

    public FakePasswordResetSender ResetEmails { get; }

    public FakeReceiptRepository Receipts { get; }

    public FakeReceiptImageStore ReceiptImages { get; }

    public FakeReceiptDuplicateFlagStore DuplicateFlags { get; }

    public FakeUnitOfWork UnitOfWork { get; }

    public FakeQuotaPeriodRenewalService QuotaRenewal { get; }


    public FakeMerchantRepository Merchants { get; }

    public FakeCategoryRepository Categories { get; }

    public FakeCategoryRuleRepository CategoryRules { get; }

    public FakeCategoryRuleReadModel LearnedRules { get; }

    public FakeBudgetRepository Budgets { get; }

    public FakeWarrantyRepository Warranties { get; }

    public FakeOpenReturnsReadModel OpenReturns { get; }

    public FakeReceiptExportReadModel ReceiptExport { get; }

    public FakeMerchantInsightsReadModel MerchantInsights { get; }

    public FakeSpendingInsightsReadModel SpendingInsights { get; }

    public FakeItemInsightsReadModel ItemInsights { get; }

    public FakeVatInsightsReadModel VatInsights { get; }

    public FakePlacesInsightsReadModel PlacesInsights { get; }

    public FakeSearchReadModel Search { get; }

    public FakeUserProfileStore Profiles { get; }

    public FakeGeocoder Geocoder { get; }

    public FakeAccountEraser AccountEraser { get; }

    public FakeAdminDashboardReadModel AdminDashboard { get; }

    public FakeAdminUserReadModel AdminUsers { get; }

    public FakeUserQuotaUsageStore AdminUserQuota { get; }

    public FakeAdminQuotaReadModel AdminQuota { get; }

    public FakeAdminReceiptReadModel AdminReceipts { get; }

    public FakeAdminReceiptStore AdminReceiptStore { get; }

    public FakeAdminProcessingAttemptReadModel AdminProcessingAttempts { get; }

    public FakeAdminMerchantReadModel AdminMerchants { get; }

    public FakeAdminMerchantStore AdminMerchantStore { get; }

    public FakeAdminCategoryReadModel AdminCategories { get; }

    public FakeAdminCategoryStore AdminCategoryStore { get; }

    public FakeAdminCategoryRuleReadModel AdminCategoryRules { get; }

    public FakeAdminCategoryRuleStore AdminCategoryRuleStore { get; }

    public FakeAdminHealthReadModel AdminHealth { get; }

    public FakeAdminSettingsStore AdminSettings { get; }

    public FakeAuditLog AuditLog { get; }

    public FakeAdminAuditReadModel AdminAudit { get; }

    public FakeEmailSender EmailSender { get; }

    public string? AccessToken { get; set; }

    public IServiceProvider Services => _app.Services;

    public static Task<AuthApiHarness> StartAsync(params (string Key, string Value)[] settings) =>
        StartAsync(mapProbeEndpoints: null, settings);

    public static Task<AuthApiHarness> StartWithWebRootAsync(
        string webRootPath,
        params (string Key, string Value)[] settings) =>
        StartAsync(mapProbeEndpoints: null, webRootPath, settings);

    public static Task<AuthApiHarness> StartAsync(
        Action<IEndpointRouteBuilder>? mapProbeEndpoints,
        params (string Key, string Value)[] settings) =>
        StartAsync(mapProbeEndpoints, webRootPath: null, settings);

    private static async Task<AuthApiHarness> StartAsync(
        Action<IEndpointRouteBuilder>? mapProbeEndpoints,
        string? webRootPath,
        params (string Key, string Value)[] settings)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            WebRootPath = webRootPath,
        });

        builder.WebHost.UseTestServer();

        var configuration = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Kvitton"] = UnusableConnectionString,

            ["Jwt:Issuer"] = TestIssuer,
            ["Jwt:Audience"] = TestAudience,
            ["Jwt:SigningKey"] = TestSigningKey,
            ["Jwt:AccessTokenMinutes"] = "15",

            ["RefreshToken:PersistentDays"] = "30",
            ["RefreshToken:SessionHours"] = "12",

            ["Identity:RequireConfirmedEmail"] = "true",
            ["Identity:MaxFailedAttempts"] = "5",
            ["Identity:LockoutMinutes"] = "15",

            ["RateLimiting:Enabled"] = "false",

            ["BackgroundProcessing:Enabled"] = "false",

            ["Email:Provider"] = "Log",
            ["Email:From"] = "no-reply@kvitton.tests",
            ["Email:AppBaseUrl"] = "https://kvitton.tests",
        };

        foreach (var (key, value) in settings)
        {
            configuration[key] = value;
        }

        builder.Configuration.AddInMemoryCollection(configuration);

        builder.Services.AddKvittonApi(builder.Configuration);

        var accounts = new FakeAccountDirectory();
        var identity = new FakeIdentityService(accounts);
        var refreshTokens = new FakeRefreshTokenService();
        var verificationEmails = new FakeEmailVerificationSender(accounts);
        var resetEmails = new FakePasswordResetSender(accounts);

        builder.Services.AddSingleton(accounts);
        builder.Services.AddSingleton<IIdentityService>(identity);
        builder.Services.AddSingleton<IRefreshTokenService>(refreshTokens);
        builder.Services.AddSingleton<IEmailVerificationSender>(verificationEmails);
        builder.Services.AddSingleton<IPasswordResetSender>(resetEmails);

        var receipts = new FakeReceiptRepository();
        var receiptImages = new FakeReceiptImageStore();
        var duplicateFlags = new FakeReceiptDuplicateFlagStore();
        var unitOfWork = new FakeUnitOfWork();

        var quotaRenewal = new FakeQuotaPeriodRenewalService();


        var merchants = new FakeMerchantRepository();

        var categories = new FakeCategoryRepository();

        var categoryRules = new FakeCategoryRuleRepository();
        var learnedRules = new FakeCategoryRuleReadModel();

        var budgets = new FakeBudgetRepository();

        var warranties = new FakeWarrantyRepository();

        var openReturns = new FakeOpenReturnsReadModel();

        var receiptExport = new FakeReceiptExportReadModel();

        var merchantInsights = new FakeMerchantInsightsReadModel();

        var spendingInsights = new FakeSpendingInsightsReadModel();

        var itemInsights = new FakeItemInsightsReadModel();

        var vatInsights = new FakeVatInsightsReadModel();

        var placesInsights = new FakePlacesInsightsReadModel();

        var searchReadModel = new FakeSearchReadModel();

        var profiles = new FakeUserProfileStore();
        var geocoder = new FakeGeocoder();

        var accountEraser = new FakeAccountEraser();

        var adminDashboard = new FakeAdminDashboardReadModel();

        var adminUsers = new FakeAdminUserReadModel();

        var adminUserQuota = new FakeUserQuotaUsageStore();

        var adminQuota = new FakeAdminQuotaReadModel();

        var adminReceipts = new FakeAdminReceiptReadModel();
        var adminReceiptStore = new FakeAdminReceiptStore();

        var adminProcessingAttempts = new FakeAdminProcessingAttemptReadModel();

        var adminMerchants = new FakeAdminMerchantReadModel();
        var adminMerchantStore = new FakeAdminMerchantStore();

        var adminCategories = new FakeAdminCategoryReadModel();
        var adminCategoryStore = new FakeAdminCategoryStore();
        var adminCategoryRules = new FakeAdminCategoryRuleReadModel();
        var adminCategoryRuleStore = new FakeAdminCategoryRuleStore();

        var adminHealth = new FakeAdminHealthReadModel();

        var adminSettings = new FakeAdminSettingsStore();

        var auditLog = new FakeAuditLog();

        var adminAudit = new FakeAdminAuditReadModel();

        var emailSender = new FakeEmailSender();

        builder.Services.AddSingleton<IReceiptRepository>(receipts);
        builder.Services.AddSingleton<IReceiptImageStore>(receiptImages);
        builder.Services.AddSingleton<IReceiptDuplicateFlagStore>(duplicateFlags);
        builder.Services.AddSingleton<IUnitOfWork>(unitOfWork);
        builder.Services.AddSingleton(new ReceiptReanalysisAvailability(
            builder.Configuration["Tests:EnableReanalysis"] == "true"));
        builder.Services.AddSingleton<IQuotaPeriodRenewalService>(quotaRenewal);
        builder.Services.AddSingleton<IMerchantRepository>(merchants);
        builder.Services.AddSingleton<ICategoryRepository>(categories);
        builder.Services.AddSingleton<ICategoryRuleRepository>(categoryRules);
        builder.Services.AddSingleton<ICategoryRuleReadModel>(learnedRules);
        builder.Services.AddSingleton<IBudgetRepository>(budgets);
        builder.Services.AddSingleton<IWarrantyRepository>(warranties);
        builder.Services.AddSingleton<IOpenReturnsReadModel>(openReturns);
        builder.Services.AddSingleton<IReceiptExportReadModel>(receiptExport);
        builder.Services.AddSingleton<IMerchantInsightsReadModel>(merchantInsights);
        builder.Services.AddSingleton<ISpendingPeriodReader>(spendingInsights);
        builder.Services.AddSingleton<ISpendingInsightsReadModel>(spendingInsights);
        builder.Services.AddSingleton<IItemInsightsReadModel>(itemInsights);
        builder.Services.AddSingleton<IVatInsightsReadModel>(vatInsights);
        builder.Services.AddSingleton<IPlacesInsightsReadModel>(placesInsights);
        builder.Services.AddSingleton<ISearchReadModel>(searchReadModel);
        builder.Services.AddSingleton<IUserProfileStore>(profiles);
        builder.Services.AddSingleton<IGeocoder>(geocoder);
        builder.Services.AddSingleton<IAccountEraser>(accountEraser);
        builder.Services.AddSingleton<IAdminDashboardReadModel>(adminDashboard);
        builder.Services.AddSingleton<IAdminUserReadModel>(adminUsers);
        builder.Services.AddSingleton<IUserQuotaUsageStore>(adminUserQuota);
        builder.Services.AddSingleton<IAdminQuotaReadModel>(adminQuota);
        builder.Services.AddSingleton<IAdminReceiptReadModel>(adminReceipts);
        builder.Services.AddSingleton<IAdminReceiptStore>(adminReceiptStore);
        builder.Services.AddSingleton<IAdminProcessingAttemptReadModel>(adminProcessingAttempts);
        builder.Services.AddSingleton<IAdminMerchantReadModel>(adminMerchants);
        builder.Services.AddSingleton<IAdminMerchantStore>(adminMerchantStore);
        builder.Services.AddSingleton<IAdminCategoryReadModel>(adminCategories);
        builder.Services.AddSingleton<IAdminCategoryStore>(adminCategoryStore);
        builder.Services.AddSingleton<IAdminCategoryRuleReadModel>(adminCategoryRules);
        builder.Services.AddSingleton<IAdminCategoryRuleStore>(adminCategoryRuleStore);
        builder.Services.AddSingleton<IAdminHealthReadModel>(adminHealth);
        builder.Services.AddSingleton<IAdminSettingsStore>(adminSettings);
        builder.Services.AddSingleton<IAuditLog>(auditLog);
        builder.Services.AddSingleton<IAdminAuditReadModel>(adminAudit);
        builder.Services.AddSingleton<IEmailSender>(emailSender);

        var app = builder.Build();

        app.Use(async (context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(CallerAddress);

            await next(context);
        });

        app.UseKvittonApi();

        mapProbeEndpoints?.Invoke(app);

        await app.StartAsync();

        var cookies = new CookieContainer();

        var client = new HttpClient(new CookieJarHandler(cookies, app.GetTestServer().CreateHandler()))
        {
            BaseAddress = new Uri("https://localhost"),
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd(TestUserAgent);

        var clientWithoutCookies = new HttpClient(app.GetTestServer().CreateHandler())
        {
            BaseAddress = new Uri("https://localhost"),
        };

        clientWithoutCookies.DefaultRequestHeaders.UserAgent.ParseAdd(TestUserAgent);

        return new AuthApiHarness(
            app,
            client,
            clientWithoutCookies,
            cookies,
            accounts,
            identity,
            refreshTokens,
            verificationEmails,
            resetEmails,
            receipts,
            receiptImages,
            duplicateFlags,
            unitOfWork,
            quotaRenewal,
            merchants,
            categories,
            categoryRules,
            learnedRules,
            budgets,
            warranties,
            openReturns,
            receiptExport,
            merchantInsights,
            spendingInsights,
            itemInsights,
            vatInsights,
            placesInsights,
            searchReadModel,
            profiles,
            geocoder,
            accountEraser,
            adminDashboard,
            adminUsers,
            adminUserQuota,
            adminQuota,
            adminReceipts,
            adminReceiptStore,
            adminProcessingAttempts,
            adminMerchants,
            adminMerchantStore,
            adminCategories,
            adminCategoryStore,
            adminCategoryRules,
            adminCategoryRuleStore,
            adminHealth,
            adminSettings,
            auditLog,
            adminAudit,
            emailSender);
    }

    public IReadOnlyList<Endpoint> MappedEndpoints =>
        [.. ((IEndpointRouteBuilder)_app).DataSources.SelectMany(source => source.Endpoints)];

    public string? RefreshCookie
    {
        get
        {
            foreach (Cookie cookie in Cookies.GetCookies(new Uri("https://localhost/api/auth")))
            {
                if (string.Equals(cookie.Name, RefreshCookieName, StringComparison.Ordinal) &&
                    !string.IsNullOrEmpty(cookie.Value))
                {
                    return cookie.Value;
                }
            }

            return null;
        }
    }

    public const string RefreshCookieName = "kvitton_refresh_token";

    public void PlantRefreshCookie(string value) =>
        Cookies.Add(
            new Uri("https://localhost/api/auth"),
            new Cookie(RefreshCookieName, value, "/api/auth") { Secure = true });

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) =>
        SendAsync(HttpMethod.Post, path, body);

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (AccessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        }

        return Client.SendAsync(request);
    }

    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path);

    public Task<HttpResponseMessage> PutAsync(string path, object? body = null) =>
        SendAsync(HttpMethod.Put, path, body);

    public async Task<Guid> RegisterAsync(string email, string password)
    {
        using var response = await PostAsync("/api/auth/register", new { email, password });

        response.EnsureSuccessStatusCode();

        using var document = await ReadJsonAsync(response);

        return document.RootElement.GetProperty("userId").GetGuid();
    }

    public async Task<JsonDocument> LoginAsync(string email, string password, bool rememberMe = false)
    {
        using var response = await PostAsync(
            "/api/auth/login",
            new { email, password, rememberMe });

        response.EnsureSuccessStatusCode();

        var document = await ReadJsonAsync(response);

        AccessToken = document.RootElement.GetProperty("accessToken").GetString();

        return document;
    }

    public static string ForgeAccessToken(
        Guid userId,
        string email,
        string issuer,
        string audience,
        DateTimeOffset? expiresAt = null)
    {
        var now = DateTimeOffset.UtcNow;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", userId.ToString()),
                new Claim("email", email),
                new Claim("email_verified", "false"),
                new Claim("jti", Guid.NewGuid().ToString()),
            ]),
            IssuedAt = now.AddMinutes(-16).UtcDateTime,
            NotBefore = now.AddMinutes(-16).UtcDateTime,
            Expires = (expiresAt ?? now.AddMinutes(15)).UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey)),
                SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    public static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var document = await ReadJsonAsync(response);

        return document.RootElement.TryGetProperty("errorCode", out var code)
            ? code.GetString()
            : null;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (AccessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        }

        return await Client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        ClientWithoutCookies.Dispose();

        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private sealed class CookieJarHandler : DelegatingHandler
    {
        private readonly CookieContainer _cookies;

        public CookieJarHandler(CookieContainer cookies, HttpMessageHandler inner)
            : base(inner) =>
            _cookies = cookies;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            var header = _cookies.GetCookieHeader(uri);

            if (!string.IsNullOrEmpty(header))
            {
                request.Headers.Add("Cookie", header);
            }

            var response = await base.SendAsync(request, cancellationToken);

            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var setCookie in setCookies)
                {
                    _cookies.SetCookies(uri, setCookie);
                }
            }

            return response;
        }
    }
}
