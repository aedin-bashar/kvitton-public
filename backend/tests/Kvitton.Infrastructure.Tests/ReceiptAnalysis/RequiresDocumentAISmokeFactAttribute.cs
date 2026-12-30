namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresDocumentAISmokeFactAttribute : FactAttribute
{
    public RequiresDocumentAISmokeFactAttribute()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("KVITTON_DOCUMENTAI_SMOKE"),
                "1",
                StringComparison.Ordinal))
        {
            Skip = "Set KVITTON_DOCUMENTAI_SMOKE=1 while the local DocumentAI API is running.";
        }
    }
}
