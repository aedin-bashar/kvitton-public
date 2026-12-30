namespace Kvitton.Application.Email;

public static class EmailLanguage
{
    public const string Swedish = "sv";

    public const string English = "en";

    public static string Normalize(string? languageCode) =>
        string.Equals(languageCode, English, StringComparison.OrdinalIgnoreCase)
            ? English
            : Swedish;
}
