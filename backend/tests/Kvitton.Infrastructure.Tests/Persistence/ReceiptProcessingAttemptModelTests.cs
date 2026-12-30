using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Persistence;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Kvitton.Infrastructure.Tests.Persistence;

public class ReceiptProcessingAttemptModelTests
{
    private static readonly DateTimeOffset Started =
        new(2026, 8, 10, 9, 30, 0, TimeSpan.Zero);

    private static KvittonDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        return new KvittonDbContext(options);
    }

    private static IEntityType Entity()
    {
        using var context = CreateContext();

        return context.Model.FindEntityType(typeof(ReceiptProcessingAttempt))!;
    }

    private static NewProcessingAttempt Attempt(
        ReceiptId? receiptId = null,
        Guid? reservationId = null) =>
        NewProcessingAttempt.Ended(
            receiptId ?? ReceiptId.New(),
            attemptNumber: 2,
            ProcessingAttemptOutcome.ProviderError,
            Started,
            Started.AddMilliseconds(1750),
            reservationId ?? Guid.NewGuid(),
            "azure-op-77",
            "InternalServerError",
            "the provider returned 500");

    [Fact]
    public void The_table_is_mapped_under_the_name_the_spec_lists()
    {
        Assert.Equal("ReceiptProcessingAttempts", Entity().GetTableName());
    }

    [Fact]
    public void The_text_columns_are_the_lengths_the_writer_truncates_to()
    {
        var entity = Entity();

        Assert.Equal(
            NewProcessingAttempt.MaxProviderOperationIdLength,
            entity.FindProperty(nameof(ReceiptProcessingAttempt.ProviderOperationId))!.GetMaxLength());
        Assert.Equal(
            NewProcessingAttempt.MaxErrorCodeLength,
            entity.FindProperty(nameof(ReceiptProcessingAttempt.ErrorCode))!.GetMaxLength());
        Assert.Equal(
            NewProcessingAttempt.MaxErrorDetailLength,
            entity.FindProperty(nameof(ReceiptProcessingAttempt.ErrorDetail))!.GetMaxLength());

        Assert.Equal(200, NewProcessingAttempt.MaxProviderOperationIdLength);
        Assert.Equal(100, NewProcessingAttempt.MaxErrorCodeLength);
        Assert.Equal(1000, NewProcessingAttempt.MaxErrorDetailLength);
    }

    [Fact]
    public void The_outcome_is_a_tinyint_like_every_other_enum_in_the_schema()
    {
        Assert.Equal(
            "tinyint",
            Entity().FindProperty(nameof(ReceiptProcessingAttempt.Outcome))!.GetColumnType());
    }

    [Fact]
    public void The_finish_and_the_duration_are_nullable_and_the_start_is_not()
    {
        var entity = Entity();

        Assert.False(entity.FindProperty(nameof(ReceiptProcessingAttempt.StartedAtUtc))!.IsNullable);
        Assert.True(entity.FindProperty(nameof(ReceiptProcessingAttempt.FinishedAtUtc))!.IsNullable);
        Assert.True(entity.FindProperty(nameof(ReceiptProcessingAttempt.DurationMs))!.IsNullable);
    }

    [Fact]
    public void Both_readings_of_the_log_have_an_index()
    {
        var indexes = Entity()
            .GetIndexes()
            .Select(index => string.Join(",", index.Properties.Select(property => property.Name)))
            .ToArray();

        Assert.Contains("ReceiptId,AttemptNumber", indexes);
        Assert.Contains(nameof(ReceiptProcessingAttempt.StartedAtUtc), indexes);
    }

    [Fact]
    public void The_log_goes_with_the_receipt_it_is_about()
    {
        var key = Assert.Single(Entity().GetForeignKeys());

        Assert.Equal("Receipts", key.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Cascade, key.DeleteBehavior);

        Assert.False(
            Entity().FindProperty(nameof(ReceiptProcessingAttempt.QuotaReservationId))!.IsForeignKey());
    }

    [Fact]
    public void A_receipt_has_no_navigation_to_its_processing_log()
    {
        using var context = CreateContext();

        var receipt = context.Model.FindEntityType(typeof(Receipt))!;

        Assert.DoesNotContain(
            receipt.GetNavigations(),
            navigation => navigation.TargetEntityType.ClrType == typeof(ReceiptProcessingAttempt));

        Assert.Empty(Entity().GetNavigations());
    }

    [Fact]
    public void A_row_is_staged_and_not_written()
    {
        using var context = CreateContext();

        new SqlReceiptProcessingAttemptStore(context).Add(Attempt());

        var entry = Assert.Single(context.ChangeTracker.Entries<ReceiptProcessingAttempt>());

        Assert.Equal(EntityState.Added, entry.State);
    }

    [Fact]
    public void Everything_the_handler_decided_reaches_the_row_unchanged()
    {
        using var context = CreateContext();

        var receiptId = ReceiptId.New();
        var reservationId = Guid.NewGuid();

        var attempt = Attempt(receiptId, reservationId);

        new SqlReceiptProcessingAttemptStore(context).Add(attempt);

        var row = context.ChangeTracker.Entries<ReceiptProcessingAttempt>().Single().Entity;

        Assert.Equal(receiptId, row.ReceiptId);
        Assert.Equal(2, row.AttemptNumber);
        Assert.Equal(ProcessingAttemptOutcome.ProviderError, row.Outcome);
        Assert.Equal(Started, row.StartedAtUtc);
        Assert.Equal(Started.AddMilliseconds(1750), row.FinishedAtUtc);
        Assert.Equal(1750, row.DurationMs);
        Assert.Equal(reservationId, row.QuotaReservationId);
        Assert.Equal("azure-op-77", row.ProviderOperationId);
        Assert.Equal("InternalServerError", row.ErrorCode);
        Assert.Equal("the provider returned 500", row.ErrorDetail);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        using var context = CreateContext();

        var store = new SqlReceiptProcessingAttemptStore(context);

        Assert.Throws<ArgumentNullException>(() => store.Add(null!));
        Assert.Throws<ArgumentNullException>(() => new SqlReceiptProcessingAttemptStore(null!));
    }
}
