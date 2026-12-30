using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Kvitton.Application.Export;

internal static partial class Csv
{
    private static readonly char[] MustQuote = [',', '"', '\r', '\n'];

    public static void AppendRow(StringBuilder builder, IReadOnlyList<string?> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(',');
            }

            builder.Append(Field(cells[i]));
        }

        builder.Append('\r').Append('\n');
    }

    /// <summary>
    /// Text that came from a receipt or a person. An apostrophe keeps a spreadsheet from running it
    /// as a formula. Amounts must use <see cref="Number"/>, so that negative ones stay numbers.
    /// </summary>
    public static string? Text(string? value) =>
        value is null ? null : FormulaStart().Replace(value, "$1'");

    public static string? Number(decimal? value) =>
        value?.ToString(CultureInfo.InvariantCulture);

    public static string? Date(DateOnly? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Field(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.IndexOfAny(MustQuote) < 0
            ? value
            : $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    // Swedish Excel splits on semicolons and then ignores our quoting, so a formula can also start
    // after a semicolon, tab or line break inside the text. The last four are full-width forms.
    [GeneratedRegex(@"((?:^|[;\t\r\n])[\s""]*)(?=[=+\-@\uFF1D\uFF0B\uFF0D\uFF20])", RegexOptions.CultureInvariant)]
    private static partial Regex FormulaStart();
}
