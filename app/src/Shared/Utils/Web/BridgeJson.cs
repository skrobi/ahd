using System.Text.Json;
using System.Text.Json.Serialization;

namespace PzlEv.Shared.Utils.Web;

/// <summary>Format JSON mostka: nazwy camelCase (jak w TypeScript), wyliczenia jako tekst, daty ISO 8601.</summary>
public static class BridgeJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            // Parametry z ekranu: nieznane pola = błąd (literówka w nazwie pola nie przechodzi po cichu).
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
