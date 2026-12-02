namespace PzlEv.Shared.Utils.Web;

/// <summary>Kontekst aplikacji dla ekranu webowego (App.GetInfo): wersja, środowisko, użytkownik, baza, ekran, WebView2.</summary>
public sealed record AppInfo(string AppVersion, string Environment, string User, string Database, string Screen, string WebViewVersion);
