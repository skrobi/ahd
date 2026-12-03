namespace PzlEv.Shared.Utils.Web;

/// <summary>Pozycja menu modułów: Route – trasa ekranu webowego (app/web/src/App.tsx, np. "import"); Badge – licznik (opcjonalny).</summary>
public sealed record ShellModule(string Key, string Label, string? Badge, string Route);

/// <summary>Powłoka (pasek środowiska, menu, stopka): środowisko, konto Windows, wersja aplikacji, opis bazy, moduły w kolejności menu.</summary>
public sealed record ShellMenu(string Environment, string User, string AppVersion, string Database, IReadOnlyList<ShellModule> Modules);

/// <summary>Metody ekranu powłoki (ScreenDispatcher.ShellScreen): Shell.GetMenu – menu modułów z listy modułów (Shell/ModuleCatalog.cs).</summary>
public static class ShellBridgeMethods
{
    public static void Register(BridgeRouter router, Func<ShellMenu> menu) =>
        router.Register("Shell.GetMenu", _ => Task.FromResult(menu()));
}
