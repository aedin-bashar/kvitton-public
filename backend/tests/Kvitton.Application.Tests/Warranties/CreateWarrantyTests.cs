using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Receipts;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;
using FakeReceipts = Kvitton.Application.Tests.Receipts.FakeReceiptRepository;

namespace Kvitton.Application.Tests.Warranties;

public class CreateWarrantyTests
{
    private static readonly Guid Caller = Guid.Parse("a1a1a1a1-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 8, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_warranty_is_staged_under_the_caller_committed_and_answered_with_its_expiry()
    {
        var world = new World();
        var receipt = WarrantyReceipts.Reviewed(Caller, transactionDate: new DateOnly(2026, 1, 15));
        world.Receipts.Add(receipt);

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, null, "Kaffebryggare", 24, PurchaseDate: null, "kvitto i lådan"));

        Assert.True(result.IsSuccess);
        Assert.Equal("Kaffebryggare", result.Value.ProductName);
        Assert.Equal(24, result.Value.WarrantyMonths);
        Assert.Equal(new DateOnly(2026, 1, 15), result.Value.PurchaseDate);
        Assert.Equal(new DateOnly(2028, 1, 15), result.Value.ExpiresOn);
        Assert.Equal(receipt.Id.Value, result.Value.ReceiptId);
        Assert.False(result.Value.HasExpired);

        var staged = Assert.Single(world.Warranties.Added);
        Assert.Equal(Caller, staged.UserId);
        Assert.Equal(result.Value.Id, staged.Id.Value);
        Assert.Equal(1, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_explicit_purchase_date_overrides_the_receipts_transaction_date()
    {
        var world = new World();
        var receipt = WarrantyReceipts.Reviewed(Caller, transactionDate: new DateOnly(2026, 1, 15));
        world.Receipts.Add(receipt);

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, null, "Stol", 12, new DateOnly(2025, 12, 1), null));

        Assert.True(result.IsSuccess);
        Assert.Equal(new DateOnly(2025, 12, 1), result.Value.PurchaseDate);
        Assert.Equal(new DateOnly(2026, 12, 1), result.Value.ExpiresOn);
    }

    [Fact]
    public async Task A_receipt_with_no_transaction_date_and_no_supplied_date_is_a_validation_failure()
    {
        var world = new World();
        var receipt = WarrantyReceipts.Reviewed(Caller, transactionDate: null);
        world.Receipts.Add(receipt);

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, null, "Stol", 12, PurchaseDate: null, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Warranties.Added);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_receipt_that_is_not_the_callers_is_receipt_not_found()
    {
        var world = new World();
        world.Receipts.Add(WarrantyReceipts.Reviewed(Guid.NewGuid()));

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, ReceiptId.New(), null, "Stol", 12, new DateOnly(2026, 1, 1), null));

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.NotFound, result.Error);
        Assert.Empty(world.Warranties.Added);
    }

    [Fact]
    public async Task A_receipt_that_is_still_processing_is_receipt_invalid_state()
    {
        var world = new World();
        var receipt = WarrantyReceipts.StillProcessing(Caller);
        world.Receipts.Add(receipt);

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, null, "Stol", 12, new DateOnly(2026, 1, 1), null));

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
    }

    [Fact]
    public async Task A_line_id_the_receipt_does_not_have_is_receipt_invalid_state()
    {
        var world = new World();
        var receipt = WarrantyReceipts.Reviewed(Caller, transactionDate: new DateOnly(2026, 1, 15));
        world.Receipts.Add(receipt);

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, Guid.NewGuid(), "Stol", 12, PurchaseDate: null, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ReceiptErrors.InvalidState, result.Error);
    }

    [Fact]
    public async Task The_receipts_own_line_is_accepted()
    {
        var world = new World();
        var receipt = WarrantyReceipts.Reviewed(Caller, transactionDate: new DateOnly(2026, 1, 15));
        world.Receipts.Add(receipt);
        var lineId = receipt.Items.Single().Id;

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, lineId, "Kaffebryggare", 24, PurchaseDate: null, null));

        Assert.True(result.IsSuccess);
        Assert.Equal(lineId, result.Value.ReceiptItemId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_product_name_is_refused(string productName)
    {
        var world = new World();
        var receipt = WarrantyReceipts.Reviewed(Caller, transactionDate: new DateOnly(2026, 1, 15));
        world.Receipts.Add(receipt);

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, null, productName, 12, PurchaseDate: null, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(601)]
    public async Task A_warranty_length_outside_the_range_is_refused(int months)
    {
        var world = new World();
        var receipt = WarrantyReceipts.Reviewed(Caller, transactionDate: new DateOnly(2026, 1, 15));
        world.Receipts.Add(receipt);

        var result = await world.CreateAsync(new CreateWarranty(
            Caller, receipt.Id, null, "Stol", months, PurchaseDate: null, null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    [Fact]
    public async Task A_request_that_names_no_user_is_refused()
    {
        var world = new World();

        var result = await world.CreateAsync(new CreateWarranty(
            Guid.Empty, ReceiptId.New(), null, "Stol", 12, new DateOnly(2026, 1, 1), null));

        Assert.True(result.IsFailure);
        Assert.Equal(ValidationErrors.Failed, result.Error);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World()
        {
            var services = new ServiceCollection();

            services.AddKvittonApplication();
            services.AddSingleton<IWarrantyRepository>(Warranties);
            services.AddSingleton<IReceiptRepository>(Receipts);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(new FakeClock(Now));

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeWarrantyRepository Warranties { get; } = new();

        public FakeReceipts Receipts { get; } = new();

        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Task<Result<WarrantyView>> CreateAsync(
            CreateWarranty command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
