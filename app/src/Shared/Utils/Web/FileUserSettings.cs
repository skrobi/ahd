using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Ustawienia widoku w pliku JSON w profilu użytkownika Windows (%LOCALAPPDATA%\PZL-EV\ustawienia-uzytkownika.json –
/// folder jest osobny dla każdego konta Windows; wewnątrz dodatkowo sekcja konta AD). Układ: { konto: { ekran: { klucz: wartość } } }.
/// Plik uszkodzony albo niedostępny – ustawienia domyślne (odczyt) i wyjątek IOException (zapis). Bez bazy: ustawienia
/// nie przechodzą na inny komputer.
/// </summary>
public sealed class FileUserSettings(string path, string account) : IUserSettings
{
    private static readonly Lock Gate = new();

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PZL-EV", "ustawienia-uzytkownika.json");

    public IReadOnlyDictionary<string, JsonElement> Read(string scope)
    {
        lock (Gate)
        {
            var section = Load()[account]?[scope] as JsonObject;
            return section is null
                ? new Dictionary<string, JsonElement>()
                : section.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value));
        }
    }

    public void Write(string scope, string key, JsonElement value)
    {
        lock (Gate)
        {
            var root = Load();
            var user = root[account] as JsonObject ?? (JsonObject)(root[account] = new JsonObject());
            var section = user[scope] as JsonObject ?? (JsonObject)(user[scope] = new JsonObject());
            section[key] = JsonNode.Parse(value.GetRawText());
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Zapis przez plik tymczasowy – przerwany zapis nie psuje ustawień.
            var temp = path + ".tmp";
            File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, overwrite: true);
        }
    }

    private JsonObject Load()
    {
        try
        {
            return File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject root ? root : new JsonObject();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new JsonObject();
        }
    }
}
