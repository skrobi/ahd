using System.Text.Json;

namespace PzlEv.Shared.Utils.Web;

/// <summary>Parametry App.SaveSetting: klucz ustawienia ekranu i wartość JSON (np. true, „compact”, { … }).</summary>
public sealed record SaveSettingRequest(string Key, JsonElement Value);
