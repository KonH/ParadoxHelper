using System.Text.Json;
using System.Text.Json.Serialization;

namespace ParadoxHelper.Eu5.Snapshot;

internal static class Eu5SnapshotJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };
}
