using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Common.Validation;
using Kvitton.Application.Quotas;
using Kvitton.Application.Receipts;
using Kvitton.Application.Tests.Quotas;
using Kvitton.Domain.Receipts;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Tests.Receipts;

public class UploadReceiptTests
{
    private static readonly Guid Owner = Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab01");

    private static readonly DateTimeOffset Now =
        new(2026, 8, 4, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_accepted_upload_answers_with_the_new_receipt_queued()
    {
        var world = new World();

        var result = await world.UploadAsync(UploadBytes.Jpeg());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Duplicate);
        Assert.Equal(ReceiptStatus.Queued, result.Value.Stored?.Status);

        var receipt = Assert.Single(world.Receipts.Added);

        Assert.Equal(receipt.Id, result.Value.Stored?.Id);
        Assert.Equal(Owner, receipt.UserId);
        Assert.Equal(ReceiptStatus.Queued, receipt.Status);
    }

    [Fact]
    public async Task The_image_is_persisted_before_the_receipt_is_queued()
    {
        var world = new World();

        await world.UploadAsync(UploadBytes.Jpeg());

        Assert.Equal(
            [ReceiptStatus.Uploaded, ReceiptStatus.Queued],
            world.UnitOfWork.StatusAtEachSave);

        Assert.Equal([1, 1], world.UnitOfWork.ImagesStagedAtEachSave);
    }

    [Fact]
    public async Task The_processor_is_told_the_format_the_bytes_were_found_to_be()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        await world.UploadAsync(content);

        var call = Assert.Single(world.Processor.Calls);

        Assert.Equal(ReceiptImageFormat.Jpeg, call.Format);

        Assert.Same(content, call.Content);
    }

    [Fact]
    public async Task The_stored_image_carries_what_spec_7_3_records_about_it()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        await world.UploadAsync(content, fileName: "kvitto.jpg");

        var receipt = Assert.Single(world.Receipts.Added);
        var image = Assert.Single(world.Images.Added);

        Assert.Equal(receipt.Id, image.ReceiptId);
        Assert.Same(content, image.Content);
        Assert.Equal("image/jpeg", image.ContentType);
        Assert.Equal("kvitto.jpg", image.OriginalFileName);
        Assert.Equal(1200, image.Width);
        Assert.Equal(1600, image.Height);
        Assert.Equal(new byte[] { 1, 2, 3 }, image.Thumbnail);
        Assert.Equal(Now, image.UploadedAtUtc);
    }

    [Fact]
    public async Task The_receipt_and_its_image_are_stamped_with_the_same_instant()
    {
        var world = new World();

        await world.UploadAsync(UploadBytes.Jpeg());

        var receipt = Assert.Single(world.Receipts.Added);
        var image = Assert.Single(world.Images.Added);

        Assert.Equal(Now, receipt.CreatedAtUtc);
        Assert.Equal(image.UploadedAtUtc, receipt.CreatedAtUtc);
    }

    [Fact]
    public async Task Queueing_is_stamped_with_the_clock_as_it_reads_then()
    {
        var world = new World();

        var queuedAt = Now.AddSeconds(3);

        world.UnitOfWork.OnSave = () => world.Clock.UtcNow = queuedAt;

        await world.UploadAsync(UploadBytes.Jpeg());

        var receipt = Assert.Single(world.Receipts.Added);

        Assert.Equal(Now, receipt.CreatedAtUtc);
        Assert.Equal(queuedAt, receipt.UpdatedAtUtc);
    }

    [Fact]
    public async Task A_png_is_stored_as_a_png()
    {
        var world = new World();

        var png = new byte[]
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
        };

        var result = await world.UploadAsync(png);

        Assert.True(result.IsSuccess);
        Assert.Equal("image/png", Assert.Single(world.Images.Added).ContentType);
    }

    [Fact]
    public async Task Bytes_that_are_not_one_of_the_three_formats_are_refused()
    {
        var world = new World();

        var result = await world.UploadAsync(UploadBytes.NotAnImage());

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);

        Assert.Empty(world.Processor.Calls);
        Assert.Empty(world.Receipts.Added);
        Assert.Empty(world.Images.Added);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_file_of_an_accepted_format_that_is_not_whole_is_refused_differently()
    {
        var world = new World();

        var result = await world.UploadAsync(UploadBytes.TruncatedJpeg());

        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
        Assert.NotEqual(ReceiptErrors.FileTypeNotSupported, result.Error);
        Assert.Empty(world.Processor.Calls);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_upload_over_the_byte_limit_is_refused_before_anything_looks_at_it()
    {
        var world = new World(new TestUploadLimits(MaxUploadBytes: 128, MaxStoredBytes: 128));

        var result = await world.UploadAsync(UploadBytes.Jpeg(length: 129));

        Assert.Equal(ReceiptErrors.FileTooLarge, result.Error);

        Assert.Empty(world.Processor.Calls);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task An_upload_exactly_on_the_byte_limit_is_accepted()
    {
        var world = new World(new TestUploadLimits(MaxUploadBytes: 128, MaxStoredBytes: 128));

        var result = await world.UploadAsync(UploadBytes.Jpeg(length: 128));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task An_image_that_converts_to_more_than_the_stored_limit_is_refused()
    {
        var world = new World(
            new TestUploadLimits(MaxUploadBytes: 4096, MaxStoredBytes: 100),
            FakeReceiptImageProcessor.Producing(storedBytes: 101));

        var result = await world.UploadAsync(UploadBytes.Jpeg());

        Assert.Equal(ReceiptErrors.FileTooLarge, result.Error);

        Assert.Single(world.Processor.Calls);
        Assert.Empty(world.Receipts.Added);
        Assert.Empty(world.Images.Added);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_failed_decode_is_the_processors_own_refusal_and_nothing_is_stored()
    {
        var world = new World(
            TestUploadLimits.Default,
            FakeReceiptImageProcessor.Refusing(ReceiptErrors.FileCorrupt));

        var result = await world.UploadAsync(UploadBytes.Jpeg());

        Assert.Equal(ReceiptErrors.FileCorrupt, result.Error);
        Assert.Empty(world.Receipts.Added);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_command_with_no_owner_is_refused_before_the_handler_runs()
    {
        var world = new World();

        var result = await world.SendAsync(
            new UploadReceipt(Guid.Empty, UploadBytes.Jpeg(), null));

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Processor.Calls);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_command_breaking_two_rules_is_refused_once_and_says_only_that()
    {
        var world = new World();

        var result = await world.SendAsync(new UploadReceipt(Guid.Empty, null!, null));

        Assert.Equal("validation.failed", result.Error.Code);
    }

    [Fact]
    public async Task An_empty_file_is_an_unsupported_type_rather_than_a_validation_failure()
    {
        var world = new World();

        var result = await world.UploadAsync([]);

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
    }

    [Fact]
    public async Task A_coordinate_sent_with_the_upload_is_recorded_as_device_gps()
    {
        var world = new World();

        await world.UploadAsync(UploadBytes.Jpeg(), latitude: 59.3293m, longitude: 18.0686m);

        var receipt = Assert.Single(world.Receipts.Added);

        Assert.Equal(59.3293m, receipt.Latitude);
        Assert.Equal(18.0686m, receipt.Longitude);
        Assert.Equal(ReceiptLocationSource.DeviceGps, receipt.LocationSource);
        Assert.Equal(Now, receipt.LocationCapturedAtUtc);
    }

    [Fact]
    public async Task An_upload_with_no_coordinates_has_no_location()
    {
        var world = new World();

        await world.UploadAsync(UploadBytes.Jpeg());

        var receipt = Assert.Single(world.Receipts.Added);

        Assert.Null(receipt.Latitude);
        Assert.Null(receipt.Longitude);
        Assert.Null(receipt.LocationSource);
        Assert.Null(receipt.LocationCapturedAtUtc);
    }

    [Theory]
    [InlineData(90.0001, 18.0686)]
    [InlineData(-90.0001, 18.0686)]
    [InlineData(59.3293, 180.0001)]
    [InlineData(59.3293, -180.0001)]
    public async Task A_coordinate_outside_its_range_is_refused(double latitude, double longitude)
    {
        var world = new World();

        var result = await world.UploadAsync(
            UploadBytes.Jpeg(),
            latitude: (decimal)latitude,
            longitude: (decimal)longitude);

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Receipts.Added);
    }

    [Theory]
    [InlineData(59.3293, null)]
    [InlineData(null, 18.0686)]
    public async Task One_coordinate_without_the_other_is_refused(double? latitude, double? longitude)
    {
        var world = new World();

        var result = await world.UploadAsync(
            UploadBytes.Jpeg(),
            latitude: (decimal?)latitude,
            longitude: (decimal?)longitude);

        Assert.Equal(ValidationErrors.Failed, result.Error);
        Assert.Empty(world.Receipts.Added);
    }

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData(@"..\..\windows\win.ini", "win.ini")]
    [InlineData(@"C:\Users\someone\kvitto.jpg", "kvitto.jpg")]
    [InlineData("kvitto.jpg:$DATA", "DATA")]
    [InlineData("ICA Maxi 2026-08-04.jpeg", "ICA Maxi 2026-08-04.jpeg")]
    [InlineData("IMG_0042.HEIC", "IMG_0042.HEIC")]
    [InlineData("räksmörgås.jpg", "räksmörgås.jpg")]
    [InlineData("kvitto\u202Egpj.exe", "kvittogpj.exe")]
    [InlineData("kvitto\r\n.jpg", "kvitto.jpg")]
    [InlineData("kvitto<script>.jpg", "kvittoscript.jpg")]
    public async Task The_file_name_is_reduced_to_something_safe_to_show(string sent, string stored)
    {
        var world = new World();

        await world.UploadAsync(UploadBytes.Jpeg(), fileName: sent);

        Assert.Equal(stored, Assert.Single(world.Images.Added).OriginalFileName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u202E\u202D")]
    [InlineData("///")]
    public async Task A_name_with_nothing_usable_left_is_stored_as_no_name(string? sent)
    {
        var world = new World();

        await world.UploadAsync(UploadBytes.Jpeg(), fileName: sent);

        Assert.Null(Assert.Single(world.Images.Added).OriginalFileName);
    }

    [Fact]
    public async Task An_absurdly_long_name_is_cut_to_what_the_column_holds()
    {
        var world = new World();

        await world.UploadAsync(UploadBytes.Jpeg(), fileName: new string('a', 4000) + ".jpg");

        Assert.Equal(255, Assert.Single(world.Images.Added).OriginalFileName?.Length);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_processor_and_the_save()
    {
        var world = new World();

        using var cancellation = new CancellationTokenSource();

        await world.UploadAsync(UploadBytes.Jpeg(), cancellationToken: cancellation.Token);

        Assert.Equal(cancellation.Token, world.Processor.LastToken);
        Assert.Equal(cancellation.Token, world.UnitOfWork.LastToken);
    }

    [Fact]
    public async Task Two_uploads_of_the_same_bytes_are_two_receipts_when_both_are_asked_for()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        var first = await world.UploadAsync(content);

        world.AlreadyHolds(content);

        var second = await world.UploadAsync(content, allowDuplicate: true);

        Assert.NotEqual(first.Value.Stored?.Id, second.Value.Stored?.Id);
        Assert.Equal(2, world.Receipts.Added.Count);
    }

    [Fact]
    public async Task An_upload_the_caller_already_has_is_refused_and_names_what_they_have()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        var existing = world.AlreadyHolds(content);

        var result = await world.UploadAsync(content);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Stored);
        Assert.Equal(existing, result.Value.Duplicate);
    }

    [Fact]
    public async Task A_refused_duplicate_leaves_no_row_and_no_transaction_behind()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        world.AlreadyHolds(content);

        await world.UploadAsync(content);

        Assert.Empty(world.Receipts.Added);
        Assert.Empty(world.Images.Added);
        Assert.Empty(world.DuplicateFlags.Added);
        Assert.Equal(0, world.UnitOfWork.Saves);
    }

    [Fact]
    public async Task A_converted_image_is_matched_on_what_will_be_stored_not_on_what_arrived()
    {
        var converted = UploadBytes.Jpeg(length: 96);

        var world = new World(
            TestUploadLimits.Default,
            FakeReceiptImageProcessor.Converting(converted));

        world.AlreadyHolds(converted);

        var result = await world.UploadAsync(UploadBytes.Jpeg(length: 64));

        Assert.NotNull(result.Value.Duplicate);
        Assert.Empty(world.Receipts.Added);
    }

    [Fact]
    public async Task Someone_elses_copy_of_the_same_image_does_not_block_the_upload()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        world.AlreadyHolds(content, owner: Guid.Parse("6f1f3c1e-0000-4000-8000-00000000ab02"));

        var result = await world.UploadAsync(content);

        Assert.NotNull(result.Value.Stored);
        Assert.Single(world.Receipts.Added);
    }

    [Fact]
    public async Task Bytes_that_are_not_an_image_are_refused_before_the_duplicate_lookup_runs()
    {
        var world = new World();

        var result = await world.UploadAsync(UploadBytes.NotAnImage());

        Assert.Equal(ReceiptErrors.FileTypeNotSupported, result.Error);
        Assert.Empty(world.Receipts.LookedUp);
    }

    [Fact]
    public async Task The_override_stores_the_second_copy()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        world.AlreadyHolds(content);

        var result = await world.UploadAsync(content, allowDuplicate: true);

        Assert.NotNull(result.Value.Stored);
        Assert.Equal(ReceiptStatus.Queued, result.Value.Stored.Status);

        Assert.Null(result.Value.Duplicate);
    }

    [Fact]
    public async Task The_override_records_which_receipt_the_new_one_is_a_copy_of()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        var existing = world.AlreadyHolds(content);

        var result = await world.UploadAsync(content, allowDuplicate: true);

        var flag = Assert.Single(world.DuplicateFlags.Added);

        Assert.Equal(result.Value.Stored?.Id, flag.ReceiptId);
        Assert.Equal(existing.Id, flag.MatchedReceiptId);
        Assert.Equal(DuplicateMatchKind.ExactHash, flag.Kind);
        Assert.Equal(DuplicateResolution.KeptBoth, flag.Resolution);

        Assert.Equal(1m, flag.Score);

        Assert.Equal(Now, flag.DetectedAtUtc);
        Assert.Equal(Now, flag.ResolvedAtUtc);
    }

    [Fact]
    public async Task The_flag_is_in_the_same_transaction_as_the_receipt_it_names()
    {
        var world = new World();

        var content = UploadBytes.Jpeg();

        world.AlreadyHolds(content);

        await world.UploadAsync(content, allowDuplicate: true);

        Assert.Equal([1, 1], world.UnitOfWork.FlagsStagedAtEachSave);
    }

    [Fact]
    public async Task The_override_on_an_upload_that_is_not_a_duplicate_records_nothing()
    {
        var world = new World();

        var result = await world.UploadAsync(UploadBytes.Jpeg(), allowDuplicate: true);

        Assert.NotNull(result.Value.Stored);
        Assert.Empty(world.DuplicateFlags.Added);
    }

    [Fact]
    public async Task The_cancellation_token_reaches_the_duplicate_lookup()
    {
        var world = new World();

        using var cancellation = new CancellationTokenSource();

        await world.UploadAsync(UploadBytes.Jpeg(), cancellationToken: cancellation.Token);

        Assert.Equal(cancellation.Token, world.Receipts.LastDuplicateToken);
    }

    private sealed class World
    {
        private readonly ServiceProvider _provider;

        public World(
            IReceiptUploadLimits? limits = null,
            FakeReceiptImageProcessor? processor = null)
        {
            Processor = processor ?? new FakeReceiptImageProcessor();

            UnitOfWork = new FakeUnitOfWork(Receipts)
            {
                Images = Images,
                DuplicateFlags = DuplicateFlags,
            };

            var services = new ServiceCollection();

            services.AddKvittonApplication();

            services.AddSingleton(Receipts);
            services.AddSingleton<IReceiptRepository>(Receipts);
            services.AddSingleton<IReceiptImageStore>(Images);
            services.AddSingleton<IReceiptDuplicateFlagStore>(DuplicateFlags);
            services.AddSingleton<IReceiptImageProcessor>(Processor);
            services.AddSingleton<IUnitOfWork>(UnitOfWork);
            services.AddSingleton<IClock>(Clock);
            services.AddSingleton<IReceiptUploadLimits>(limits ?? TestUploadLimits.Default);

            services.AddSingleton<IQuotaPeriodRenewalService>(QuotaRenewal);

            _provider = services.BuildServiceProvider(validateScopes: true);
        }

        public FakeReceiptRepository Receipts { get; } = new();

        public FakeQuotaPeriodRenewalService QuotaRenewal { get; } = new();

        public FakeReceiptImageStore Images { get; } = new();

        public FakeReceiptDuplicateFlagStore DuplicateFlags { get; } = new();

        public FakeReceiptImageProcessor Processor { get; }

        public FakeUnitOfWork UnitOfWork { get; }

        public FakeClock Clock { get; } = new(Now);

        public ExactDuplicateMatch AlreadyHolds(
            byte[] content,
            Guid? owner = null,
            DateTimeOffset? uploadedAtUtc = null)
        {
            var match = new ExactDuplicateMatch(
                ReceiptId.New(),
                ReceiptStatus.Confirmed,
                uploadedAtUtc ?? Now.AddDays(-2));

            Receipts.Duplicates.Add((FileHash.Compute(content), owner ?? Owner, match));

            return match;
        }

        public Task<Result<UploadReceiptOutcome>> UploadAsync(
            byte[] content,
            string? fileName = null,
            bool allowDuplicate = false,
            decimal? latitude = null,
            decimal? longitude = null,
            CancellationToken cancellationToken = default) =>
            SendAsync(
                new UploadReceipt(Owner, content, fileName, allowDuplicate, latitude, longitude),
                cancellationToken);

        public Task<Result<UploadReceiptOutcome>> SendAsync(
            UploadReceipt command,
            CancellationToken cancellationToken = default) =>
            _provider
                .CreateScope()
                .ServiceProvider
                .GetRequiredService<IDispatcher>()
                .SendAsync(command, cancellationToken);
    }
}
