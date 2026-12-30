using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kvitton.Application.Privacy;

internal static class MyDataJsonWriter
{
    internal const string EntryName = "data.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static byte[] Write(MyDataDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, Options));
    }
}
