namespace Kvitton.Domain.Quotas;

public static class QuotaPeriodKey
{
    public const int Length = 7;

    public static bool IsValid(string? key)
    {
        if (key is not { Length: Length } || key[4] is not '-')
        {
            return false;
        }

        foreach (var index in (ReadOnlySpan<int>)[0, 1, 2, 3, 5, 6])
        {
            if (key[index] is < '0' or > '9')
            {
                return false;
            }
        }

        var month = ((key[5] - '0') * 10) + (key[6] - '0');

        return month is >= 1 and <= 12;
    }

    public static string Require(string key, string parameterName)
    {
        if (!IsValid(key))
        {
            throw new ArgumentException(
                $"'{key}' is not a quota period key. Expected YYYY-MM, such as '2026-07'.",
                parameterName);
        }

        return key;
    }
}
