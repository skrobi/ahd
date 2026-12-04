using System.Text.Json;

namespace PzlEv.Shared.Utils.Web;

/// <summary>
/// Ustawienia widoku zapamiętywane dla użytkownika (np. zwinięte panele Pulpitu) – w zakresie ekranu (klucz modułu):
/// ekran czyta i zapisuje tylko swoje. Implementacja: FileUserSettings (plik w profilu Windows użytkownika).
/// </summary>
public interface IUserSettings
{
    IReadOnlyDictionary<string, JsonElement> Read(string scope);

    void Write(string scope, string key, JsonElement value);
}
