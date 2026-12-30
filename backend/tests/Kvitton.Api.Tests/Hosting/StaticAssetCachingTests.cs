using Kvitton.Api.Hosting;

namespace Kvitton.Api.Tests.Hosting;

public class StaticAssetCachingTests
{
    [Theory]
    [InlineData("main-TQ6DKE5X.js")]
    [InlineData("styles-JMIX3RPX.css")]
    [InlineData("chunk-B7V3l_ZZ.js")]
    [InlineData("chunk-C-KMz0vP.js")]
    [InlineData("chunk-BoxLRZ-2.js")]
    [InlineData("worker-4WVLHBPO.js")]
    [InlineData("polyfills-A1b2C3d4.js")]
    [InlineData("layers-2x-TBM42ERR.png")]
    public void A_content_hashed_name_is_immutable_for_a_year(string fileName)
    {
        Assert.Equal(StaticAssetCaching.Immutable, StaticAssetCaching.CacheControlFor(fileName));
    }

    [Theory]
    [InlineData("index.html")]
    [InlineData("favicon.ico")]
    [InlineData("manifest.sv.webmanifest")]
    [InlineData("manifest.en.webmanifest")]
    [InlineData("ngsw.json")]
    [InlineData("ngsw-worker.js")]
    [InlineData("safety-worker.js")]
    [InlineData("worker-basic.min.js")]
    [InlineData("icon-192x192.png")]
    [InlineData("icon-512x512.png")]
    public void An_un_hashed_name_is_revalidated(string fileName)
    {
        Assert.Equal(StaticAssetCaching.Revalidate, StaticAssetCaching.CacheControlFor(fileName));
    }
}
