using System.ComponentModel.DataAnnotations;

namespace Kvitton.Infrastructure.BackgroundProcessing;

public sealed class BackgroundProcessingOptions
{
    public const string SectionName = "BackgroundProcessing";

    [Range(1, 3600)]
    public int ProcessingPollSeconds { get; set; } = 10;

    [Range(1, 1440)]
    public int StuckReceiptTimeoutMinutes { get; set; } = 15;

    public bool Enabled { get; set; } = true;
}
