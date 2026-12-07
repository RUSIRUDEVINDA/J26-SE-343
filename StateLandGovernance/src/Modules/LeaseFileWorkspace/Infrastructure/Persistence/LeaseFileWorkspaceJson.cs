using System.Text.Json;

namespace StateLandGovernance.LeaseFileWorkspace.Infrastructure.Persistence;

internal static class LeaseFileWorkspaceJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static Dictionary<string, bool> ReadBoolMap(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, bool>();
        }

        return JsonSerializer.Deserialize<Dictionary<string, bool>>(json, Options)
            ?? new Dictionary<string, bool>();
    }

    public static string WriteBoolMap(IReadOnlyDictionary<string, bool> map) =>
        JsonSerializer.Serialize(map, Options);

    public static IReadOnlyList<string> ReadStringList(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<string>();
        }

        return JsonSerializer.Deserialize<List<string>>(json, Options)
            ?? new List<string>();
    }

    public static string WriteStringList(IEnumerable<string> values) =>
        JsonSerializer.Serialize(values, Options);
}