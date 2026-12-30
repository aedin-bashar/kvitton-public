using Kvitton.Application.Admin;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminReceiptReadModel : IAdminReceiptReadModel
{
    private const string MerchantNameProperty =
        Configurations.ReceiptConfiguration.MerchantNameRawProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private readonly KvittonDbContext _context;

    public SqlAdminReceiptReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<AdminReceiptPage> ListAsync(
        AdminReceiptListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var matching = Matching(_context, criteria.Status, criteria.UserId);

        var totalCount = await matching.CountAsync(cancellationToken).ConfigureAwait(false);

        var rows = await Page(_context, matching, criteria.Order, criteria.Skip, criteria.Take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var mapped = rows
            .Select(row => new AdminReceiptRow(
                row.ReceiptId,
                row.UserId,
                row.Email ?? string.Empty,
                row.Status,
                row.WaitingReason,
                row.FailureReason,
                row.NextAutomaticRetryAtUtc,
                row.LastProcessingAttemptAtUtc,
                row.ProcessingAttemptCount,
                row.MerchantName,
                row.TotalAmount,
                row.CurrencyCode,
                row.TransactionDate,
                row.UploadedAtUtc,
                row.UpdatedAtUtc))
            .ToArray();

        return new AdminReceiptPage(mapped, totalCount);
    }

    internal static IQueryable<Receipt> Matching(
        KvittonDbContext context,
        ReceiptStatus? status,
        Guid? userId)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matching = context.Receipts.AsNoTracking();

        if (status is { } wantedStatus)
        {
            matching = matching.Where(receipt => receipt.Status == wantedStatus);
        }

        if (userId is { } wantedOwner)
        {
            matching = matching.Where(receipt => receipt.UserId == wantedOwner);
        }

        return matching;
    }

    internal static IQueryable<AdminReceiptProjection> Page(
        KvittonDbContext context,
        IQueryable<Receipt> matching,
        ReceiptListOrder order,
        int skip,
        int take)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(matching);

        var ordered = order is ReceiptListOrder.OldestFirst
            ? matching.OrderBy(receipt => receipt.CreatedAtUtc).ThenBy(receipt => receipt.Id)
            : matching
                .OrderByDescending(receipt => receipt.CreatedAtUtc)
                .ThenByDescending(receipt => receipt.Id);

        return ordered
            .Skip(skip)
            .Take(take)
            .Select(receipt => new AdminReceiptProjection
            {
                ReceiptId = receipt.Id,
                UserId = receipt.UserId,
                Email = context.Users
                    .Where(user => user.Id == receipt.UserId)
                    .Select(user => user.Email)
                    .FirstOrDefault(),
                Status = receipt.Status,
                WaitingReason = receipt.WaitingReason,
                FailureReason = receipt.FailureReason,
                NextAutomaticRetryAtUtc = receipt.NextAutomaticRetryAtUtc,
                LastProcessingAttemptAtUtc = receipt.LastProcessingAttemptAtUtc,
                ProcessingAttemptCount = receipt.ProcessingAttemptCount,
                MerchantName = EF.Property<string?>(receipt, MerchantNameProperty),
                TotalAmount = EF.Property<decimal?>(receipt, TotalAmountProperty),
                CurrencyCode = receipt.CurrencyCode,
                TransactionDate = EF.Property<DateOnly?>(receipt, TransactionDateProperty),
                UploadedAtUtc = receipt.CreatedAtUtc,
                UpdatedAtUtc = receipt.UpdatedAtUtc,
            });
    }
}

internal sealed class AdminReceiptProjection
{
    public ReceiptId ReceiptId { get; init; }

    public Guid UserId { get; init; }

    public string? Email { get; init; }

    public ReceiptStatus Status { get; init; }

    public ReceiptWaitingReason? WaitingReason { get; init; }

    public ReceiptFailureReason? FailureReason { get; init; }

    public DateTimeOffset? NextAutomaticRetryAtUtc { get; init; }

    public DateTimeOffset? LastProcessingAttemptAtUtc { get; init; }

    public int ProcessingAttemptCount { get; init; }

    public string? MerchantName { get; init; }

    public decimal? TotalAmount { get; init; }

    public string? CurrencyCode { get; init; }

    public DateOnly? TransactionDate { get; init; }

    public DateTimeOffset UploadedAtUtc { get; init; }

    public DateTimeOffset UpdatedAtUtc { get; init; }
}
