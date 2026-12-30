using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Kvitton.Api.RateLimiting;
using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace Kvitton.Api.Endpoints;

public sealed record UploadReceiptResponse(Guid Id, string Status);



public sealed record DuplicateMatchResponse(
    Guid ReceiptId,
    string Status,
    DateTimeOffset UploadedAtUtc);

public sealed record ReceiptListResponse(
    IReadOnlyList<ReceiptListItemResponse> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ReceiptListItemResponse(
    Guid Id,
    string Status,
    string? WaitingReason,
    string? FailureReason,
    DateTimeOffset? NextAutomaticRetryAtUtc,
    DateTimeOffset UploadedAtUtc,
    string? MerchantName,
    decimal? TotalAmount,
    string? CurrencyCode,
    string? MerchantAddress,
    DateOnly? PurchaseDate,
    TimeOnly? PurchaseTime,
    ReceiptReanalysis? Reanalysis = null,
    string? CategoryNameSv = null,
    string? CategoryNameEn = null);

public sealed record ExtractedFieldResponse<T>(
    T Value,
    decimal? Confidence,
    string? OriginalText,
    bool WasUserCorrected);

public sealed record ReceiptItemResponse(
    Guid Id,
    string Description,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TotalPrice,
    decimal? VatRate,
    string? ProductCode,
    decimal? Confidence,
    int SortOrder,
    bool WasUserCorrected);

public sealed record ReceiptDuplicateResponse(
    Guid MatchedReceiptId,
    string MatchKind,
    decimal Score,
    DateTimeOffset DetectedAtUtc,
    string Resolution,
    DateTimeOffset? ResolvedAtUtc);

public sealed record DuplicateResolutionRequest(Guid? MatchedReceiptId, string? Resolution);

public sealed record TotalsCheckResponse(
    string Status,
    decimal? ExpectedTotal,
    decimal? Difference);

public sealed record ReceiptCategoryResponse(
    Guid Id,
    string Key,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex);

public sealed record ReceiptDetailResponse(
    Guid Id,
    string Status,
    string? WaitingReason,
    string? FailureReason,
    DateTimeOffset? WaitingSinceUtc,
    DateTimeOffset? NextAutomaticRetryAtUtc,
    DateTimeOffset UploadedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    string? CurrencyCode,
    ExtractedFieldResponse<string>? Merchant,
    ExtractedFieldResponse<DateOnly>? TransactionDate,
    ExtractedFieldResponse<TimeOnly>? TransactionTime,
    ExtractedFieldResponse<decimal>? Subtotal,
    ExtractedFieldResponse<decimal>? TotalTax,
    ExtractedFieldResponse<decimal>? Tip,
    ExtractedFieldResponse<decimal>? Total,
    TotalsCheckResponse TotalsCheck,
    IReadOnlyList<ReceiptItemResponse> Items,
    IReadOnlyList<ReceiptDuplicateResponse> Duplicates,
    ReceiptCategoryResponse? Category,
    Guid? MerchantId,
    bool IsBusinessExpense,
    string? MerchantAddress,
    ReceiptReanalysis? Reanalysis = null);

public sealed record ExtractedItemRequest(
    Guid? Id,
    string? Description,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TotalPrice,
    decimal? VatRate,
    string? ProductCode);

public sealed record UpdateExtractedDataRequest(
    string? Merchant,
    DateOnly? TransactionDate,
    TimeOnly? TransactionTime,
    string? CurrencyCode,
    decimal? Subtotal,
    decimal? TotalTax,
    decimal? Tip,
    decimal? Total,
    IReadOnlyList<ExtractedItemRequest?>? Items);

public sealed record UpdateReceiptCategoryRequest(Guid? CategoryId);


public sealed record UpdateReceiptCategoryResponse(bool RuleLearned);

public sealed record ClearReceiptLocationsResponse(int Cleared);

public static class ReceiptEndpoints
{
    public static IEndpointRouteBuilder MapReceiptEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapPost("/api/receipts", UploadAsync)
            .WithName("UploadReceipt")
            .RequireAuthorization(KvittonPolicies.VerifiedEmail)

            .RequireRateLimiting(KvittonRateLimitPolicies.Upload)

            .DisableAntiforgery();


        endpoints
            .MapGet("/api/receipts/{id:guid}/image", GetImageAsync)
            .WithName("GetReceiptImage")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/receipts/{id:guid}/thumbnail", GetThumbnailAsync)
            .WithName("GetReceiptThumbnail")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/receipts", ListAsync)
            .WithName("ListReceipts")
            .RequireAuthorization();

        endpoints
            .MapGet("/api/receipts/{id:guid}", GetAsync)
            .WithName("GetReceipt")
            .RequireAuthorization();

        endpoints
            .MapPut("/api/receipts/{id:guid}/extracted-data", UpdateExtractedDataAsync)
            .WithName("UpdateReceiptExtractedData")
            .RequireAuthorization();

        endpoints.MapPost("/api/receipts/{id:guid}/reanalyze", ReanalyzeAsync)
            .WithName("ReanalyzeReceipt")
            .RequireAuthorization()
            .RequireRateLimiting(KvittonRateLimitPolicies.Upload);

        endpoints
            .MapPost("/api/receipts/{id:guid}/duplicate-resolution", ResolveDuplicateAsync)
            .WithName("ResolveReceiptDuplicate")
            .RequireAuthorization();

        endpoints
            .MapPut("/api/receipts/{id:guid}/category", UpdateCategoryAsync)
            .WithName("UpdateReceiptCategory")
            .RequireAuthorization();

        endpoints
            .MapDelete("/api/receipts/{id:guid}", DeleteAsync)
            .WithName("DeleteReceipt")
            .RequireAuthorization();

        endpoints
            .MapDelete("/api/receipts/location", ClearLocationAsync)
            .WithName("ClearReceiptLocations")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> ListAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        string? status = null,
        string? order = null,
        string? category = null,
        string? merchant = null,
        string? q = null,
        string? page = null,
        string? pageSize = null,
        DateOnly? from = null,
        DateOnly? to = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!TryParseStatus(status, out var wantedStatus) ||
            !TryParseOrder(order, out var wantedOrder) ||
            !TryParseCategory(category, out var wantedCategory) ||
            !TryParseMerchant(merchant, out var wantedMerchant) ||
            !TryParseCount(page, 1, out var wantedPage) ||
            !TryParseCount(pageSize, ListReceipts.DefaultPageSize, out var wantedPageSize))
        {
            return MalformedQuery();
        }

        var result = await dispatcher.SendAsync(
            new ListReceipts(
                userId,
                wantedStatus,
                wantedCategory,
                wantedOrder,
                wantedPage,
                wantedPageSize,
                wantedMerchant,
                string.IsNullOrWhiteSpace(q) ? null : q,
                from,
                to),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            listed => TypedResults.Ok(new ReceiptListResponse(
                [.. listed.Items.Select(item => new ReceiptListItemResponse(
                    item.Id.Value,
                    item.Status.ToString(),
                    item.WaitingReason?.ToString(),
                    item.FailureReason?.ToString(),
                    item.NextAutomaticRetryAtUtc,
                    item.UploadedAtUtc,
                    item.MerchantName,
                    item.TotalAmount,
                    item.CurrencyCode,
                    item.MerchantAddress,
                    item.PurchaseDate,
                    item.PurchaseTime,
                    item.Reanalysis,
                    item.CategoryNameSv,
                    item.CategoryNameEn))],
                wantedPage,
                wantedPageSize,
                listed.TotalCount)),
            Refuse);
    }

    internal static async Task<IResult> GetAsync(
        Guid id,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundReceipt();
        }

        var result = await dispatcher.SendAsync(
            new GetReceipt(userId, new ReceiptId(id)),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            receipt => TypedResults.Ok(new ReceiptDetailResponse(
                receipt.Id.Value,
                receipt.Status.ToString(),
                receipt.WaitingReason?.ToString(),
                receipt.FailureReason?.ToString(),
                receipt.WaitingSinceUtc,
                receipt.NextAutomaticRetryAtUtc,
                receipt.UploadedAtUtc,
                receipt.UpdatedAtUtc,
                receipt.ConfirmedAtUtc,
                receipt.CurrencyCode,

                Field(receipt.Merchant, static merchant => merchant.Value),
                Field(receipt.TransactionDate, static date => date),
                Field(receipt.TransactionTime, static time => time),

                Field(receipt.Subtotal, static money => money.Amount),
                Field(receipt.TotalTax, static money => money.Amount),
                Field(receipt.Tip, static money => money.Amount),
                Field(receipt.Total, static money => money.Amount),

                new TotalsCheckResponse(
                    receipt.TotalsCheck.Status.ToString(),
                    receipt.TotalsCheck.ExpectedTotal?.Amount,
                    receipt.TotalsCheck.Difference?.Amount),
                [.. receipt.Items.Select(static item => new ReceiptItemResponse(
                    item.Id,
                    item.Values.Description,
                    item.Values.Quantity,
                    item.Values.UnitPrice,
                    item.Values.TotalPrice,
                    item.Values.VatRate,
                    item.Values.ProductCode,
                    item.Confidence,
                    item.SortOrder,
                    item.WasUserCorrected))],

                [.. receipt.Duplicates.Select(static duplicate => new ReceiptDuplicateResponse(
                    duplicate.MatchedReceiptId.Value,
                    duplicate.Kind.ToString(),
                    duplicate.Score,
                    duplicate.DetectedAtUtc,
                    duplicate.Resolution.ToString(),
                    duplicate.ResolvedAtUtc))],

                receipt.Category is { } category
                    ? new ReceiptCategoryResponse(
                        category.Id,
                        category.Key,
                        category.NameSv,
                        category.NameEn,
                        category.IconName,
                        category.ColorHex)
                    : null,

                receipt.MerchantId,

                receipt.IsBusinessExpense,
                receipt.MerchantAddress, receipt.Reanalysis)),
            Refuse);
    }

    private static ExtractedFieldResponse<TWire>? Field<TValue, TWire>(
        ExtractedField<TValue>? field,
        Func<TValue, TWire> value)
        where TValue : notnull =>
        field is null
            ? null
            : new ExtractedFieldResponse<TWire>(
                value(field.Value),
                field.Confidence,
                field.OriginalText,
                field.WasUserCorrected);

    internal static bool TryParseStatus(string? value, out ReceiptStatus? status)
    {
        status = null;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (!char.IsAsciiLetter(value[0]) ||
            !Enum.TryParse<ReceiptStatus>(value, ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            return false;
        }

        status = parsed;

        return true;
    }

    private static bool TryParseOrder(string? value, out ReceiptListOrder order)
    {
        order = ReceiptListOrder.NewestFirst;

        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        if (string.Equals(value, "newest", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "oldest", StringComparison.OrdinalIgnoreCase))
        {
            order = ReceiptListOrder.OldestFirst;

            return true;
        }

        switch (value.ToLowerInvariant())
        {
            case "merchant-asc":
                order = ReceiptListOrder.MerchantAscending;
                return true;
            case "merchant-desc":
                order = ReceiptListOrder.MerchantDescending;
                return true;
            case "amount-asc":
                order = ReceiptListOrder.AmountAscending;
                return true;
            case "amount-desc":
                order = ReceiptListOrder.AmountDescending;
                return true;
            case "currency-asc":
                order = ReceiptListOrder.CurrencyAscending;
                return true;
            case "currency-desc":
                order = ReceiptListOrder.CurrencyDescending;
                return true;
            case "address-asc":
                order = ReceiptListOrder.AddressAscending;
                return true;
            case "address-desc":
                order = ReceiptListOrder.AddressDescending;
                return true;
            case "purchasedate-asc":
                order = ReceiptListOrder.PurchaseDateAscending;
                return true;
            case "purchasedate-desc":
                order = ReceiptListOrder.PurchaseDateDescending;
                return true;
            case "status-asc":
                order = ReceiptListOrder.StatusAscending;
                return true;
            case "status-desc":
                order = ReceiptListOrder.StatusDescending;
                return true;
            default:
                return false;
        }
    }

    internal static bool TryParseMerchant(string? value, out MerchantId? merchant)
    {
        merchant = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!Guid.TryParse(value, CultureInfo.InvariantCulture, out var parsed) || parsed == Guid.Empty)
        {
            return false;
        }

        merchant = new MerchantId(parsed);

        return true;
    }

    internal static bool TryParseCategory(string? value, out ReceiptCategoryFilter category)
    {
        category = ReceiptCategoryFilter.Any;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
        {
            category = ReceiptCategoryFilter.Uncategorised;

            return true;
        }

        if (!Guid.TryParse(value, CultureInfo.InvariantCulture, out var parsed)
            || parsed == Guid.Empty)
        {
            return false;
        }

        category = ReceiptCategoryFilter.For(new CategoryId(parsed));

        return true;
    }

    private static bool TryParseCount(string? value, int fallback, out int count)
    {
        count = fallback;

        return string.IsNullOrEmpty(value)
            || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out count);
    }

    internal static async Task<IResult> UploadAsync(
        HttpRequest request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        IReceiptUploadLimits limits,
        CancellationToken cancellationToken,
        bool allowDuplicate = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(limits);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (!request.HasFormContentType)
        {
            return MalformedUpload();
        }

        var form = await request.ReadFormAsync(cancellationToken).ConfigureAwait(false);

        var file = form.Files.Count > 0 ? form.Files[0] : null;

        if (file is null)
        {
            return MalformedUpload();
        }

        if (!TryParseCoordinate(form["latitude"], out var latitude) ||
            !TryParseCoordinate(form["longitude"], out var longitude))
        {
            return MalformedUpload();
        }

        var content = await ReadAtMostAsync(
            file.OpenReadStream(),
            limits.MaxUploadBytes + 1,
            cancellationToken).ConfigureAwait(false);

        var result = await dispatcher.SendAsync(
            new UploadReceipt(userId, content, file.FileName, allowDuplicate, latitude, longitude),
            cancellationToken).ConfigureAwait(false);

        return result.Match(Answer, Refuse);
    }

    private static bool TryParseCoordinate(StringValues value, out decimal? coordinate)
    {
        var raw = value.Count > 0 ? value[0] : null;

        if (string.IsNullOrEmpty(raw))
        {
            coordinate = null;
            return true;
        }

        if (decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            coordinate = parsed;
            return true;
        }

        coordinate = null;
        return false;
    }

    internal static Task<IResult> GetImageAsync(
        Guid id,
        HttpResponse response,
        IReceiptImageStore images,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);

        return ServeAsync(id, response, currentUser, images.OpenAsync, cancellationToken);
    }

    internal static Task<IResult> GetThumbnailAsync(
        Guid id,
        HttpResponse response,
        IReceiptImageStore images,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);

        return ServeAsync(id, response, currentUser, images.OpenThumbnailAsync, cancellationToken);
    }

    private static async Task<IResult> ServeAsync(
        Guid id,
        HttpResponse response,
        ICurrentUser currentUser,
        Func<ReceiptId, Guid, CancellationToken, Task<ReceiptImageContent?>> open,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundImage();
        }

        var image = await open(new ReceiptId(id), userId, cancellationToken).ConfigureAwait(false);

        if (image is null)
        {
            return NotFoundImage();
        }

        response.Headers.CacheControl = "private, max-age=31536000, immutable";

        response.Headers.ContentDisposition = "inline";

        response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        response.Headers.XContentTypeOptions = "nosniff";

        return TypedResults.Stream(
            image.Content,
            image.ContentType,
            entityTag: new EntityTagHeaderValue($"\"{image.FileHash.ToHex()}\""));
    }

    private static IResult Answer(UploadReceiptOutcome outcome) =>
        outcome.Duplicate is { } duplicate
            ? Problem(
                StatusCodes.Status409Conflict,
                "You already have this receipt",
                "Kvitton already has a receipt with exactly this image. Send the upload again with "
                    + "?allowDuplicate=true to keep both.",
                ReceiptErrors.DuplicateExact.Code,
                new DuplicateMatchResponse(
                    duplicate.Id.Value,
                    duplicate.Status.ToString(),
                    duplicate.UploadedAtUtc))
            : TypedResults.Created(
                $"/api/receipts/{outcome.Stored!.Id.Value}",
                new UploadReceiptResponse(
                    outcome.Stored.Id.Value,
                    outcome.Stored.Status.ToString()));

    private static async Task<byte[]> ReadAtMostAsync(
        Stream stream,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        await using (stream.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();

            var chunk = new byte[81_920];
            var remaining = maxBytes;

            while (remaining > 0)
            {
                var read = await stream
                    .ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, remaining)), cancellationToken)
                    .ConfigureAwait(false);

                if (read == 0)
                {
                    break;
                }

                buffer.Write(chunk, 0, read);
                remaining -= read;
            }

            return buffer.ToArray();
        }
    }

    private static IResult Refuse(Error error)
    {
        if (error == ReceiptErrors.FileTypeNotSupported)
        {
            return Problem(
                StatusCodes.Status415UnsupportedMediaType,
                "Unsupported file type",
                "That file is not a JPEG, a PNG, or a HEIC photograph.",
                error.Code);
        }

        if (error == ReceiptErrors.FileCorrupt)
        {
            return Problem(
                StatusCodes.Status400BadRequest,
                "File is not a complete image",
                "That file is one of the accepted formats but is not whole. Take the photograph again.",
                error.Code);
        }

        if (error == ReceiptErrors.FileTooLarge)
        {
            return Problem(
                StatusCodes.Status413PayloadTooLarge,
                "File is too large",
                "That photograph is larger than Kvitton accepts.",
                error.Code);
        }

        if (error == ReceiptErrors.InvalidState)
        {
            return Problem(
                StatusCodes.Status409Conflict,
                "Receipt is not open for review",
                "That receipt is not being reviewed, or its line items have changed since it was "
                    + "loaded. Fetch it again.",
                error.Code);
        }

        if (error == ReceiptErrors.NotFound)
        {
            return NotFoundReceipt();
        }

        if (error == CategoryErrors.NotFound)
        {
            return Problem(
                StatusCodes.Status404NotFound,
                "No such category",
                "Kvitton has no category with that id.",
                error.Code);
        }

        return Problem(
            StatusCodes.Status400BadRequest,
            "Upload was refused",
            "Kvitton could not accept that upload.",
            error.Code);
    }

    private static IResult Unidentified() => Problem(
        StatusCodes.Status401Unauthorized,
        "Invalid credentials",
        "That token does not identify an account.",
        "auth.invalid_credentials");

    private static IResult MalformedUpload() => Problem(
        StatusCodes.Status400BadRequest,
        "Upload was not a file",
        "Send the photograph as a multipart/form-data request with the image as a file part.",
        "validation.failed");

    private static IResult MalformedQuery() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a receipt query",
        "status must be a receipt status name, order must be a supported receipt-table ordering, and page and "
            + "pageSize must be whole numbers.",
        "validation.failed");

    private static IResult NotFoundImage() => Problem(
        StatusCodes.Status404NotFound,
        "No such image",
        "Kvitton has no image with that id for this account.",
        ReceiptErrors.NotFound.Code);

    private static IResult NotFoundReceipt() => Problem(
        StatusCodes.Status404NotFound,
        "No such receipt",
        "Kvitton has no receipt with that id for this account.",
        ReceiptErrors.NotFound.Code);

    private static IResult Problem(
        int statusCode,
        string title,
        string detail,
        string errorCode,
        DuplicateMatchResponse? match = null)
    {
        var extensions = new Dictionary<string, object?>
        {
            ["errorCode"] = errorCode,
        };

        if (match is not null)
        {
            extensions["match"] = match;
        }

        return TypedResults.Problem(
            title: title,
            detail: detail,
            statusCode: statusCode,
            extensions: extensions);
    }

    internal static async Task<IResult> UpdateExtractedDataAsync(
        Guid id,
        UpdateExtractedDataRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundReceipt();
        }

        if (request is null || !TryReadCorrections(request, out var corrections))
        {
            return MalformedCorrection();
        }

        var result = await dispatcher.SendAsync(
            new UpdateReceiptData(userId, new ReceiptId(id), corrections),
            cancellationToken).ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    internal static async Task<IResult> UpdateCategoryAsync(
        Guid id,
        UpdateReceiptCategoryRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundReceipt();
        }

        if (request?.CategoryId is not { } categoryId || categoryId == Guid.Empty)
        {
            return MalformedCategory();
        }

        var result = await dispatcher.SendAsync(
            new CorrectReceiptCategory(userId, new ReceiptId(id), new CategoryId(categoryId)),
            cancellationToken).ConfigureAwait(false);

        return result.Match(
            outcome => TypedResults.Ok(new UpdateReceiptCategoryResponse(outcome.RuleLearned)),
            Refuse);
    }

    private static IResult MalformedCategory() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a category",
        "Send the id of the category to file this receipt under.",
        "validation.failed");

    internal static async Task<IResult> ClearLocationAsync(
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        var result = await dispatcher
            .SendAsync(new ClearReceiptLocations(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            cleared => TypedResults.Ok(new ClearReceiptLocationsResponse(cleared.Count)),
            Refuse);
    }

    internal static Task<IResult> ReanalyzeAsync(
        Guid id, IDispatcher dispatcher, ICurrentUser currentUser, CancellationToken cancellationToken) =>
        TransitionAsync(id, dispatcher, currentUser,
            static (userId, receiptId) => new ReanalyzeReceipt(userId, receiptId), cancellationToken);

    internal static Task<IResult> DeleteAsync(
        Guid id,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken) =>
        TransitionAsync(
            id,
            dispatcher,
            currentUser,
            static (userId, receiptId) => new DeleteReceipt(userId, receiptId),
            cancellationToken);

    internal static async Task<IResult> ResolveDuplicateAsync(
        Guid id,
        DuplicateResolutionRequest? request,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundReceipt();
        }

        if (request?.MatchedReceiptId is not { } matchedId || matchedId == Guid.Empty)
        {
            return MalformedResolution();
        }

        if (!TryParseResolution(request.Resolution, out var resolution))
        {
            return MalformedResolution();
        }

        var result = await dispatcher.SendAsync(
            new ResolveReceiptDuplicate(
                userId,
                new ReceiptId(id),
                new ReceiptId(matchedId),
                resolution),
            cancellationToken).ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static bool TryParseResolution(string? value, out DuplicateResolution resolution)
    {
        resolution = default;

        if (string.IsNullOrEmpty(value) ||
            !char.IsAsciiLetter(value[0]) ||
            !Enum.TryParse(value, ignoreCase: true, out resolution) ||
            !Enum.IsDefined(resolution) ||
            resolution is DuplicateResolution.Pending)
        {
            resolution = default;

            return false;
        }

        return true;
    }

    private static IResult MalformedResolution() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a duplicate decision",
        "Send the receipt this one was matched against, and either \"KeptBoth\" or \"Discarded\".",
        "validation.failed");

    private static async Task<IResult> TransitionAsync(
        Guid id,
        IDispatcher dispatcher,
        ICurrentUser currentUser,
        Func<Guid, ReceiptId, IRequest<Result>> command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(currentUser);

        if (currentUser.UserId is not { } userId)
        {
            return Unidentified();
        }

        if (id == Guid.Empty)
        {
            return NotFoundReceipt();
        }

        var result = await dispatcher
            .SendAsync(command(userId, new ReceiptId(id)), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static bool TryReadCorrections(
        UpdateExtractedDataRequest request,
        [NotNullWhen(true)] out ReceiptCorrections? corrections)
    {
        corrections = null;

        try
        {
            MerchantName? merchant = null;

            if (!string.IsNullOrWhiteSpace(request.Merchant)
                && !MerchantName.TryFrom(request.Merchant, out merchant))
            {
                return false;
            }

            var currency = string.IsNullOrWhiteSpace(request.CurrencyCode)
                ? null
                : Money.Zero(request.CurrencyCode).CurrencyCode;

            var items = new List<ReceiptItemCorrection>(request.Items?.Count ?? 0);

            foreach (var item in request.Items ?? [])
            {
                if (item?.Description is null)
                {
                    return false;
                }

                items.Add(new ReceiptItemCorrection(
                    item.Id,
                    ReceiptItemValues.From(
                        item.Description,
                        item.Quantity,
                        item.UnitPrice,
                        item.TotalPrice,
                        item.VatRate,
                        item.ProductCode)));
            }

            corrections = new ReceiptCorrections
            {
                Merchant = merchant,
                TransactionDate = request.TransactionDate,
                TransactionTime = request.TransactionTime,
                CurrencyCode = currency,
                Subtotal = request.Subtotal,
                TotalTax = request.TotalTax,
                Tip = request.Tip,
                Total = request.Total,
                Items = items,
            };

            return true;
        }
        catch (ArgumentException)
        {
            corrections = null;

            return false;
        }
    }

    private static IResult MalformedCorrection() => Problem(
        StatusCodes.Status400BadRequest,
        "Not a receipt",
        "Send the whole receipt: every line needs a description, every amount needs a currency, "
            + $"and there may be at most {UpdateReceiptData.MaxItems} lines.",
        "validation.failed");
}
