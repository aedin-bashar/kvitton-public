using System.Globalization;
using Kvitton.Application.Budgets;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Export;
using Kvitton.Application.Identity;
using Kvitton.Application.Profile;
using Kvitton.Application.Receipts;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Privacy;

internal sealed class ExportMyDataHandler : IRequestHandler<ExportMyData, Result<MyDataArchive>>
{
    private readonly IIdentityService _identity;
    private readonly IUserProfileStore _profiles;
    private readonly IReceiptExportReadModel _receipts;
    private readonly IReceiptImageStore _images;
    private readonly ICategoryRepository _categories;
    private readonly IBudgetRepository _budgets;
    private readonly IWarrantyRepository _warranties;
    private readonly IClock _clock;

    public ExportMyDataHandler(
        IIdentityService identity,
        IUserProfileStore profiles,
        IReceiptExportReadModel receipts,
        IReceiptImageStore images,
        ICategoryRepository categories,
        IBudgetRepository budgets,
        IWarrantyRepository warranties,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(budgets);
        ArgumentNullException.ThrowIfNull(warranties);
        ArgumentNullException.ThrowIfNull(clock);

        _identity = identity;
        _profiles = profiles;
        _receipts = receipts;
        _images = images;
        _categories = categories;
        _budgets = budgets;
        _warranties = warranties;
        _clock = clock;
    }

    public async Task<Result<MyDataArchive>> HandleAsync(
        ExportMyData request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await _identity
            .GetAccountAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (account is null)
        {
            return Result<MyDataArchive>.Failure(PrivacyErrors.AccountNotFound);
        }

        var profile = await _profiles
            .FindAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        var rows = await _receipts
            .ReadForExportAsync(
                request.UserId,
                status: null,
                ReceiptCategoryFilter.Any,
                cancellationToken)
            .ConfigureAwait(false);

        var categories = await _categories
            .ListForAsync(request.UserId, includeRetired: true, cancellationToken)
            .ConfigureAwait(false);

        var budgets = await _budgets
            .ListForAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        var warranties = await _warranties
            .ListForAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        var categoryNames = categories.ToDictionary(
            category => category.Id,
            category => category.NameSv);

        var images = new List<MyDataArchiveImage>();
        var receiptDocuments = new List<MyDataReceipt>(rows.Count);

        foreach (var receipt in rows)
        {
            string? imagePath = null;

            await using (var content = await _images
                .OpenAsync(receipt.ReceiptId, request.UserId, cancellationToken)
                .ConfigureAwait(false))
            {
                if (content is not null)
                {
                    var bytes = await ReadAllAsync(content.Content, cancellationToken)
                        .ConfigureAwait(false);

                    var name =
                        $"{receipt.ReceiptId.Value:D}.{Extension(content.ContentType)}";
                    imagePath = $"{MyDataArchiveWriter.ImageFolder}/{name}";

                    images.Add(new MyDataArchiveImage(imagePath, bytes));
                }
            }

            receiptDocuments.Add(ToDocument(receipt, categoryNames, imagePath));
        }

        var document = new MyDataDocument(
            MyDataDocument.FormatMarker,
            MyDataDocument.CurrentVersion,
            _clock.UtcNow,
            MyDataDocument.NoticeText,
            new MyDataAccount(
                account.UserId,
                account.Email,
                account.EmailVerified,
                [.. account.Roles]),
            profile is null ? null : ToDocument(profile),
            receiptDocuments,
            [.. categories.Where(category => !category.IsSystem).Select(ToDocument)],
            [.. budgets
                .OrderBy(budget => budget.StartDate)
                .ThenBy(budget => budget.Id.Value)
                .Select(ToDocument)],
            [.. warranties.Select(ToDocument)]);

        var zip = MyDataArchiveWriter.Write(MyDataJsonWriter.Write(document), images);

        var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime);
        var fileName = string.Create(
            CultureInfo.InvariantCulture,
            $"kvitton-mina-uppgifter-{today:yyyy-MM-dd}.zip");

        return Result<MyDataArchive>.Success(new MyDataArchive(fileName, zip));
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream memory)
        {
            return memory.ToArray();
        }

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        return buffer.ToArray();
    }

    private static string Extension(string contentType) => contentType switch
    {
        "image/png" => "png",
        _ => "jpg",
    };

    private static MyDataReceipt ToDocument(
        ReceiptExportRow receipt,
        IReadOnlyDictionary<CategoryId, string> categoryNames,
        string? imagePath)
    {
        var categoryName = receipt.CategoryId is { } id
            && categoryNames.TryGetValue(id, out var name)
            ? name
            : null;

        return new MyDataReceipt(
            receipt.ReceiptId.Value,
            receipt.Status.ToString(),
            receipt.TransactionDate,
            receipt.MerchantName,
            categoryName,
            receipt.CurrencyCode,
            receipt.Subtotal,
            receipt.Tax,
            receipt.Tip,
            receipt.Total,
            receipt.IsBusinessExpense,
            imagePath,
            [.. receipt.Items.Select(item => new MyDataReceiptItem(
                item.SortOrder,
                item.Description,
                item.Quantity,
                item.UnitPrice,
                item.TotalPrice,
                item.VatRate,
                item.ProductCode))]);
    }

    private static MyDataProfile ToDocument(StoredUserProfile profile) => new(
        profile.DisplayName,
        profile.LanguageCode,
        profile.CurrencyCode,
        profile.HomeCity,
        profile.HomeCountryCode,
        profile.HomeLatitude,
        profile.HomeLongitude,
        profile.HomeGeocodedAtUtc);

    private static MyDataCategory ToDocument(Category category) => new(
        category.Id.Value,
        category.NameSv,
        category.NameEn,
        category.IconName,
        category.ColorHex,
        category.IsActive);

    private static MyDataBudget ToDocument(Kvitton.Domain.Budgets.Budget budget) => new(
        budget.Id.Value,
        budget.CategoryId?.Value,
        budget.PeriodType.ToString(),
        budget.AmountLimit.Amount,
        budget.CurrencyCode,
        budget.StartDate,
        budget.IsActive);

    private static MyDataWarranty ToDocument(Kvitton.Domain.Warranties.WarrantyTracking warranty) => new(
        warranty.Id.Value,
        warranty.ReceiptId.Value,
        warranty.ReceiptItemId,
        warranty.ProductName,
        warranty.WarrantyMonths,
        warranty.PurchaseDate,
        warranty.ExpiresOn,
        warranty.Note,
        warranty.ReminderSentAtUtc);
}
