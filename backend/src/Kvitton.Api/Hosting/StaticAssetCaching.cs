using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Kvitton.Api.Hosting;

public static class StaticAssetCaching
{
    private static readonly Regex ContentHashed = new(
        @"-[A-Za-z0-9_-]{8}\.[A-Za-z0-9]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal const string Immutable = "public, max-age=31536000, immutable";

    internal const string Revalidate = "no-cache";

    internal static string CacheControlFor(string fileName) =>
        ContentHashed.IsMatch(fileName) ? Immutable : Revalidate;

    public static void SetCacheControl(StaticFileResponseContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Context.Response.Headers[HeaderNames.CacheControl] =
            CacheControlFor(context.File.Name);
    }
}
