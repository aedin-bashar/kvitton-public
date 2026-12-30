using System.ComponentModel.DataAnnotations;
using System.Net;

namespace Kvitton.Api.Hosting;

public sealed class ReverseProxyOptions : IValidatableObject
{
    public const string SectionName = "ReverseProxy";

    public string[] KnownProxies { get; set; } = [];

    public IEnumerable<IPAddress> ParsedProxies() => KnownProxies.Select(IPAddress.Parse);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var proxy in KnownProxies)
        {
            if (!IPAddress.TryParse(proxy, out _))
            {
                yield return new ValidationResult(
                    $"ReverseProxy:KnownProxies contains '{proxy}', which is not an IP address.",
                    [nameof(KnownProxies)]);
            }
        }
    }
}
