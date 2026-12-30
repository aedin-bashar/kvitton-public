using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class UploadReceiptHandler
    : IRequestHandler<UploadReceipt, Result<UploadReceiptOutcome>>
{
    private const int MaxFileNameLength = 255;

    private readonly IReceiptRepository _receipts;
    private readonly IReceiptImageStore _images;
    private readonly IReceiptDuplicateFlagStore _duplicateFlags;
    private readonly IReceiptImageProcessor _processor;
    private readonly IReceiptUploadLimits _limits;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public UploadReceiptHandler(
        IReceiptRepository receipts,
        IReceiptImageStore images,
        IReceiptDuplicateFlagStore duplicateFlags,
        IReceiptImageProcessor processor,
        IReceiptUploadLimits limits,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(duplicateFlags);
        ArgumentNullException.ThrowIfNull(processor);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(clock);

        _receipts = receipts;
        _images = images;
        _duplicateFlags = duplicateFlags;
        _processor = processor;
        _limits = limits;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<Result<UploadReceiptOutcome>> HandleAsync(
        UploadReceipt request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Content.Length > _limits.MaxUploadBytes)
        {
            return ReceiptErrors.FileTooLarge;
        }

        var format = ReceiptImageFormatDetector.Detect(request.Content);

        if (format.IsFailure)
        {
            return format.Error;
        }

        var processed = _processor.Process(request.Content, format.Value, cancellationToken);

        if (processed.IsFailure)
        {
            return processed.Error;
        }

        var image = processed.Value;

        if (image.Content.Length > _limits.MaxStoredBytes)
        {
            return ReceiptErrors.FileTooLarge;
        }

        var duplicate = await _receipts
            .FindDuplicateAsync(FileHash.Compute(image.Content), request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (duplicate is not null && !request.AllowDuplicate)
        {
            return UploadReceiptOutcome.AlreadyStored(duplicate);
        }

        var uploadedAtUtc = _clock.UtcNow;

        var receipt = Receipt.Upload(ReceiptId.New(), request.UserId, uploadedAtUtc);

        if (request.Latitude is { } latitude && request.Longitude is { } longitude)
        {
            receipt.RecordDeviceLocation(latitude, longitude, uploadedAtUtc);
        }

        _receipts.Add(receipt);

        _images.Add(new NewReceiptImage(
            receipt.Id,
            image.Content,
            image.ContentType,
            SanitiseFileName(request.OriginalFileName),
            image.Width,
            image.Height,
            image.Thumbnail,
            uploadedAtUtc));

        if (duplicate is not null)
        {
            _duplicateFlags.Add(new NewDuplicateFlag(
                receipt.Id,
                duplicate.Id,
                DuplicateMatchKind.ExactHash,
                NewDuplicateFlag.ExactHashScore,
                uploadedAtUtc,
                DuplicateResolution.KeptBoth,

                uploadedAtUtc));
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        receipt.Queue(_clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return UploadReceiptOutcome.Accepted(new UploadedReceipt(receipt.Id, receipt.Status));
    }

    private static string? SanitiseFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var lastSeparator = fileName.AsSpan().LastIndexOfAny('/', '\\', ':');

        var leaf = lastSeparator >= 0
            ? fileName[(lastSeparator + 1)..]
            : fileName;

        var kept = new char[Math.Min(leaf.Length, MaxFileNameLength)];
        var length = 0;

        foreach (var character in leaf)
        {
            if (length == kept.Length)
            {
                break;
            }

            if (char.IsLetterOrDigit(character)
                || character is '.' or '-' or '_' or ' ')
            {
                kept[length++] = character;
            }
        }

        var sanitised = new string(kept, 0, length).Trim();

        return sanitised.Length == 0 ? null : sanitised;
    }
}
