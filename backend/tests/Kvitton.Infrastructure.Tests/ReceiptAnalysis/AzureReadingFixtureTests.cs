using System.Text.Json;
using Azure.AI.DocumentIntelligence;

namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

public class AzureReadingFixtureTests
{
    private const int CardShapedDigits = 14;

    public static TheoryData<string> AllReadings()
    {
        var data = new TheoryData<string>();

        foreach (var name in AzureReadingFixtures.Names)
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void The_committed_readings_are_the_ones_the_suite_knows_about()
    {
        var onDisk = Directory
            .EnumerateFiles(AzureReadingFixtures.Directory, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(AzureReadingFixtures.Names.OrderBy(n => n, StringComparer.Ordinal), onDisk);
    }

    [Theory]
    [MemberData(nameof(AllReadings))]
    public void A_reading_is_the_whole_response_to_a_succeeded_operation(string name)
    {
        using var envelope = JsonDocument.Parse(AzureReadingFixtures.Envelope(name));

        Assert.Equal("succeeded", envelope.RootElement.GetProperty("status").GetString());
        Assert.True(envelope.RootElement.TryGetProperty("analyzeResult", out _));
    }

    [Theory]
    [MemberData(nameof(AllReadings))]
    public void A_reading_deserialises_into_what_the_analyzer_would_have_received(string name)
    {
        var reading = AzureReadingFixtures.Reading(name);

        Assert.Equal("prebuilt-receipt", reading.ModelId);
        Assert.Equal("2024-11-30", reading.ApiVersion);
        Assert.Single(reading.Documents);
        Assert.NotEmpty(reading.Documents[0].Fields);
    }

    [Theory]
    [MemberData(nameof(AllReadings))]
    public void Every_span_in_a_reading_still_points_at_its_own_text(string name)
    {
        var reading = AzureReadingFixtures.Reading(name);

        foreach (var page in reading.Pages)
        {
            foreach (var word in page.Words)
            {
                var span = word.Span;

                Assert.True(
                    span.Offset + span.Length <= reading.Content.Length,
                    $"{name}: a word's span runs past the end of the content.");

                Assert.Equal(word.Content, reading.Content.Substring(span.Offset, span.Length));
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllReadings))]
    public void No_reading_carries_a_sequence_long_enough_to_be_an_account_number(string name)
    {
        var reading = AzureReadingFixtures.Reading(name);
        var offenders = LongDigitRuns(reading.Content).ToArray();

        Assert.True(
            offenders.Length == 0,
            $"{name}: {offenders.Length} run(s) of {CardShapedDigits}+ digits survive, "
                + $"the first being {offenders.FirstOrDefault()?.Length} digits long.");
    }

    private static IEnumerable<string> LongDigitRuns(string content)
    {
        var run = 0;

        for (var i = 0; i <= content.Length; i++)
        {
            if (i < content.Length && char.IsAsciiDigit(content[i]))
            {
                run++;
                continue;
            }

            if (run >= CardShapedDigits)
            {
                var candidate = content.Substring(i - run, run);

                if (candidate.Any(c => c != '0'))
                {
                    yield return candidate;
                }
            }

            run = 0;
        }
    }
}

internal static class AzureReadingFixtures
{
    internal static IReadOnlyList<string> Names { get; } =
    [
        "sample-01",
        "sample-02",
        "sample-03",
        "sample-04",
        "sample-05",
        "sample-06",
    ];

    internal static string Directory { get; } =
        Path.Combine(AppContext.BaseDirectory, "ReceiptAnalysis", "Fixtures");

    internal static string Envelope(string name) =>
        File.ReadAllText(Path.Combine(Directory, $"{name}.json"));

    internal static string AnalyzeResultJson(string name)
    {
        using var envelope = JsonDocument.Parse(Envelope(name));

        return envelope.RootElement.GetProperty("analyzeResult").GetRawText();
    }

    internal static AnalyzeResult Reading(string name) =>
        AzureReadings.From(AnalyzeResultJson(name));
}
