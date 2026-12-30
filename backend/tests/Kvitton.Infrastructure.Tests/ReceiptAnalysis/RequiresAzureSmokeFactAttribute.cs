namespace Kvitton.Infrastructure.Tests.ReceiptAnalysis;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresAzureSmokeFactAttribute : FactAttribute
{
    public RequiresAzureSmokeFactAttribute()
    {
        Skip = AzureSmokeSettings.DisabledReason;
    }
}
