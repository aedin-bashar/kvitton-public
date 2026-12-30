using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;
using Kvitton.Application.Warranties;
using Kvitton.Domain.Receipts;
using Kvitton.Domain.Warranties;

namespace Kvitton.Api.Endpoints;

public sealed record WarrantyResponse(
    Guid Id,
    Guid ReceiptId,
    Guid? ReceiptItemId,
    string ProductName,
    int WarrantyMonths,
    DateOnly PurchaseDate,
    DateOnly ExpiresOn,
    string? Note,
    int DaysUntilExpiry,
    bool HasExpired);

public sealed record CreateWarrantyRequest(
    Guid? ReceiptId,
    Guid? ReceiptItemId,
    string? ProductName,
    int? WarrantyMonths,
    DateOnly? PurchaseDate,
    string? Note);

public sealed record UpdateWarrantyRequest(
    string? ProductName,
    int? WarrantyMonths,
    string? Note);

public static class WarrantyEndpoints
{
    public static IEndpointRouteBuilder MapWarrantyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints
            .MapGet("/api/warranties", ListAsync)
            .WithName("ListWarranties")
            .RequireAuthorization();

        endpoints
            .MapPost("/api/warranties", CreateAsync)
            .WithName("CreateWarranty")
            .RequireAuthorization();

        endpoints
            .MapPut("/api/warranties/{id:guid}", UpdateAsync)
            .WithName("UpdateWarranty")
            .RequireAuthorization();

        endpoints
            .MapDelete("/api/warranties/{id:guid}", DeleteAsync)
            .WithName("DeleteWarranty")
            .RequireAuthorization();

        return endpoints;
    }

    internal static async Task<IResult> ListAsync(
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
            .SendAsync(new ListWarranties(userId), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(
            warranties => TypedResults.Ok(warranties.Select(ToResponse).ToArray()),
            Refuse);
    }

    internal static async Task<IResult> CreateAsync(
        CreateWarrantyRequest? request,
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

        if (request?.ReceiptId is not { } receiptGuid
            || receiptGuid == Guid.Empty
            || !TryReadItem(request.ReceiptItemId, out var receiptItemId))
        {
            return Malformed();
        }

        var command = new CreateWarranty(
            userId,
            new ReceiptId(receiptGuid),
            receiptItemId,
            request.ProductName ?? string.Empty,
            request.WarrantyMonths ?? 0,
            request.PurchaseDate,
            request.Note);

        var result = await dispatcher.SendAsync(command, cancellationToken).ConfigureAwait(false);

        return result.Match(
            view => TypedResults.Created($"/api/warranties/{view.Id}", ToResponse(view)),
            Refuse);
    }

    internal static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateWarrantyRequest? request,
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
            return NotFoundWarranty();
        }

        var command = new UpdateWarranty(
            userId,
            new WarrantyTrackingId(id),
            request?.ProductName ?? string.Empty,
            request?.WarrantyMonths ?? 0,
            request?.Note);

        var result = await dispatcher.SendAsync(command, cancellationToken).ConfigureAwait(false);

        return result.Match(view => TypedResults.Ok(ToResponse(view)), Refuse);
    }

    internal static async Task<IResult> DeleteAsync(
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
            return TypedResults.NoContent();
        }

        var result = await dispatcher
            .SendAsync(new DeleteWarranty(userId, new WarrantyTrackingId(id)), cancellationToken)
            .ConfigureAwait(false);

        return result.Match(TypedResults.NoContent, Refuse);
    }

    private static bool TryReadItem(Guid? value, out Guid? receiptItemId)
    {
        receiptItemId = null;

        if (value is not { } guid)
        {
            return true;
        }

        if (guid == Guid.Empty)
        {
            return false;
        }

        receiptItemId = guid;

        return true;
    }

    private static WarrantyResponse ToResponse(WarrantyView warranty) => new(
        warranty.Id,
        warranty.ReceiptId,
        warranty.ReceiptItemId,
        warranty.ProductName,
        warranty.WarrantyMonths,
        warranty.PurchaseDate,
        warranty.ExpiresOn,
        warranty.Note,
        warranty.DaysUntilExpiry,
        warranty.HasExpired);

    private static IResult Refuse(Error error) => error.Code switch
    {
        "warranty.not_found" => NotFoundWarranty(),
        "receipt.not_found" => Problem(
            StatusCodes.Status404NotFound,
            "No such receipt",
            "Kvitton has no receipt with that id for this account.",
            "receipt.not_found"),
        "receipt.invalid_state" => Problem(
            StatusCodes.Status409Conflict,
            "Receipt is not ready for a warranty",
            "The receipt must be in review or confirmed, and the line must be one it has.",
            "receipt.invalid_state"),
        _ => Problem(
            StatusCodes.Status400BadRequest,
            "Warranty could not be saved",
            "Send a receipt id, a product name, and a warranty length of at least one month.",
            error.Code),
    };

    private static IResult NotFoundWarranty() => Problem(
        StatusCodes.Status404NotFound,
        "No such warranty",
        "Kvitton has no warranty with that id that this account can change.",
        WarrantyErrors.NotFound.Code);

    private static IResult Malformed() => Problem(
        StatusCodes.Status400BadRequest,
        "Warranty could not be saved",
        "Send a receipt id, a product name, and a warranty length of at least one month.",
        "validation.failed");

    private static IResult Unidentified() => Problem(
        StatusCodes.Status401Unauthorized,
        "Invalid credentials",
        "That token does not identify an account.",
        "auth.invalid_credentials");

    private static IResult Problem(int statusCode, string title, string detail, string errorCode) =>
        TypedResults.Problem(
            title: title,
            detail: detail,
            statusCode: statusCode,
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = errorCode,
            });
}
