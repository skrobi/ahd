namespace PzlEv.Shared.Utils.Web;

/// <summary>Przejście do ekranu innego modułu (Shell.Navigate) – klucz z ModuleKeys, jak INavigator.</summary>
public sealed record NavigateRequest(string ModuleKey);
