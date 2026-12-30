using System.Text;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Export;
using Kvitton.Application.Insights;
using Kvitton.Application.Merchants;
using Kvitton.Application.Tests.Categories;
using Kvitton.Application.Tests.Merchants;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Export;

public class ExportReceiptsPdfTests
{
    private static readonly Guid Owner = Guid.Parse("d1d1d1d1-0000-4000-8000-000000000001");

    private static readonly DateTimeOffset Now = new(2026, 7, 14, 9, 41, 0, TimeSpan.Zero);

    private static readonly DateOnly JulyFirst = new(2026, 7, 1);
    private static readonly DateOnly JulyLast = new(2026, 7, 31);

    private static readonly CategoryId GroceriesId =
        new(Guid.Parse("c1000000-0000-4000-8000-000000000001"));

    [Fact]
    public async Task The_report_comes_back_as_a_pdf_file()
    {
        var world = new World();

        var export = (await world.ExportAsync()).Value;

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(export.Bytes[..5]));
        Assert.True(export.Bytes.Length > 1000, "a one-page report is more than a kilobyte");
    }

    [Fact]
    public async Task The_file_name_carries_the_period_and_the_pdf_extension()
    {
        var world = new World();

        var export = (await world.ExportAsync(JulyFirst, JulyLast)).Value;

        Assert.Equal("kvitton-periodrapport-2026-07-01_2026-07-31.pdf", export.FileName);
    }

    [Fact]
    public async Task The_file_name_is_dated_from_the_period_not_the_clock()
    {
        var world = new World();

        var june = (await world.ExportAsync(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30))).Value;

        Assert.Equal("kvitton-periodrapport-2026-06-01_2026-06-30.pdf", june.FileName);
    }

    [Fact]
    public async Task A_request_with_no_period_covers_the_first_and_last_purchase()
    {
        var world = new World();
        var first = new DateOnly(2025, 7, 2);
        var last = new DateOnly(2026, 12, 23);
        world.Spending.Rows = [Row(last, 77m, null, null), Row(first, 549m, null, null)];

        var export = (await world.ExportAsync()).Value;

        Assert.Equal("kvitton-periodrapport-2025-07-02_2026-12-23.pdf", export.FileName);
        Assert.Equal((Owner, first, last, false), world.Vat.LastReceiptsRead);
        Assert.Equal((Owner, first, last), world.Spending.LastRead);
    }

    [Fact]
    public async Task An_explicit_period_reaches_all_four_insight_queries()
    {
        var world = new World();

        var from = new DateOnly(2026, 4, 1);
        var to = new DateOnly(2026, 6, 30);

        await world.ExportAsync(from, to);

        Assert.Equal(Owner, world.Spending.LastRead!.Value.UserId);
        Assert.Equal(to, world.Spending.LastRead.Value.To);
        Assert.True(world.Spending.LastRead.Value.From <= from);

        Assert.Equal((Owner, from, to, false), world.Vat.LastReceiptsRead);
        Assert.Equal(Owner, world.Spending.LastFirstVisitsRead);
        Assert.Single(world.Categories.ListedFor, Owner);
    }

    [Fact]
    public async Task A_full_report_renders_with_data_in_every_section()
    {
        var world = new World();

        world.Categories.Categories.Add(Category.CreateSystem(
            GroceriesId, "livsmedel", "Livsmedel", "Groceries", "cart", "#0d9488", 1));

        var ica = world.Merchants.Existing("ICA Maxi", Now).Id;
        var willys = world.Merchants.Existing("Willys", Now).Id;

        world.Spending.Rows =
        [
            Row(new DateOnly(2026, 7, 3), 480.00m, GroceriesId, ica),
            Row(new DateOnly(2026, 7, 9), 220.50m, GroceriesId, willys),
            Row(new DateOnly(2026, 6, 4), 300.00m, GroceriesId, ica),
        ];

        world.Vat.Receipts =
        [
            new VatReceiptRow(ReceiptId.New(), new DateOnly(2026, 7, 3), 96.00m, null, "SEK", false),
        ];
        world.Vat.Lines =
        [
            new VatRateLineRow(ReceiptId.New(), 25.00m, 72.00m),
            new VatRateLineRow(ReceiptId.New(), 12.00m, 24.00m),
        ];

        var export = (await world.ExportAsync(JulyFirst, JulyLast)).Value;

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(export.Bytes[..5]));
    }

    [Fact]
    public async Task An_empty_period_still_produces_a_valid_pdf()
    {
        var world = new World();

        var export = (await world.ExportAsync(JulyFirst, JulyLast)).Value;

        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(export.Bytes[..5]));
    }

    [Fact]
    public async Task The_request_is_refused_when_it_names_no_user()
    {
        var world = new World();

        var result = await world.SendAsync(new ExportReceiptsPdf(Guid.Empty, null, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_that_ends_before_it_starts_is_refused()
    {
        var world = new World();

        var result = await world.ExportAsync(JulyLast, JulyFirst);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_half_stated_period_is_refused(bool hasFrom, bool hasTo)
    {
        var world = new World();

        var result = await world.SendAsync(new ExportReceiptsPdf(
            Owner,
            hasFrom ? JulyFirst : null,
            hasTo ? JulyLast : null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_period_starting_on_the_first_day_of_the_calendar_is_refused()
    {
        var world = new World();

        var result = await world.ExportAsync(DateOnly.MinValue, JulyLast);

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private static SpendingReceiptRow Row(
        DateOnly date,
        decimal? total,
        CategoryId? category,
        MerchantId? merchant) =>
        new(ReceiptId.New(), date, total, total is null ? null : "SEK", category, merchant);

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<ISpendingInsightsReadModel>(Spending);
            services.AddSingleton<ISpendingPeriodReader>(Spending);
            services.AddSingleton<IVatInsightsReadModel>(Vat);
            services.AddSingleton<IMerchantRepository>(Merchants);
            services.AddSingleton<ICategoryRepository>(Categories);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeSpendingInsightsReadModel Spending { get; } = new();

        public FakeVatInsightsReadModel Vat { get; } = new();

        public FakeMerchantRepository Merchants { get; } = new();

        public FakeCategoryRepository Categories { get; } = new();

        public Task<Result<ReceiptPdfExport>> ExportAsync(
            DateOnly? from = null,
            DateOnly? to = null,
            CancellationToken cancellationToken = default) =>
            SendAsync(new ExportReceiptsPdf(Owner, from, to), cancellationToken);

        public Task<Result<ReceiptPdfExport>> SendAsync(
            ExportReceiptsPdf request,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(request, cancellationToken);
    }

    private sealed class FakeSpendingInsightsReadModel : ISpendingInsightsReadModel, ISpendingPeriodReader
    {
        public IReadOnlyList<SpendingReceiptRow> Rows { get; set; } = [];

        public IReadOnlyList<MerchantFirstVisit> FirstVisits { get; set; } = [];

        public (Guid UserId, DateOnly From, DateOnly To)? LastRead { get; private set; }

        public Guid? LastFirstVisitsRead { get; private set; }

        public Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken = default)
        {
            LastRead = (userId, from, to);

            return Task.FromResult(Rows);
        }

        public Task<SpendingPeriod?> ReadPeriodAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.Count == 0
                ? null
                : new SpendingPeriod(Rows.Min(row => row.Date), Rows.Max(row => row.Date)));

        public Task<DateOnly?> ReadEarliestDateAsync(
            Guid userId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.Select(row => (DateOnly?)row.Date).Min());

        public Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            LastFirstVisitsRead = userId;

            return Task.FromResult(FirstVisits);
        }
    }

    private sealed class FakeVatInsightsReadModel : IVatInsightsReadModel
    {
        public IReadOnlyList<VatReceiptRow> Receipts { get; set; } = [];

        public IReadOnlyList<VatRateLineRow> Lines { get; set; } = [];

        public (Guid UserId, DateOnly From, DateOnly To, bool BusinessOnly)? LastReceiptsRead
        {
            get;
            private set;
        }

        public (Guid UserId, DateOnly From, DateOnly To, bool BusinessOnly)? LastRateLinesRead
        {
            get;
            private set;
        }

        public Task<IReadOnlyList<VatReceiptRow>> ReadReceiptsAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            bool businessOnly,
            CancellationToken cancellationToken = default)
        {
            LastReceiptsRead = (userId, from, to, businessOnly);

            return Task.FromResult(Receipts);
        }

        public Task<IReadOnlyList<VatRateLineRow>> ReadRateLinesAsync(
            Guid userId,
            DateOnly from,
            DateOnly to,
            bool businessOnly,
            CancellationToken cancellationToken = default)
        {
            LastRateLinesRead = (userId, from, to, businessOnly);

            return Task.FromResult(Lines);
        }
    }
}
