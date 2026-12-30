namespace Kvitton.Application.Common;

public sealed record Error
{
    private Error(string code) => Code = code;

    public string Code { get; }

    public static Error From(string code)
    {
        if (!IsWellFormed(code))
        {
            throw new ArgumentException(
                $"'{code}' is not an error code: spec §17.6 codes are 'prefix.name' in lower "
                + "case, using letters, digits and underscores.",
                nameof(code));
        }

        return new Error(code);
    }

    public override string ToString() => Code;

    private static bool IsWellFormed(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return false;
        }

        var dot = code.IndexOf('.');

        if (dot <= 0 || dot == code.Length - 1 || code.IndexOf('.', dot + 1) >= 0)
        {
            return false;
        }

        foreach (var character in code)
        {
            if (character is not '.' and not '_'
                && !char.IsAsciiLetterLower(character)
                && !char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return true;
    }
}
