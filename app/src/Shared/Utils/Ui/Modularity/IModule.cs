using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Shared.Utils.Ui.Modularity;

/// <summary>
/// Kontrakt modułu funkcjonalnego (docs/architektura.md, rozdz. 5.2–5.3). Moduł to folder Modules/&lt;Nazwa&gt;/
/// z jednym plikiem wejścia &lt;Nazwa&gt;Module.cs implementującym ten interfejs. Shell zna moduły wyłącznie
/// przez ten kontrakt – lista modułów jest w Shell/ModuleCatalog.cs.
/// </summary>
public interface IModule
{
    /// <summary>Klucz z ModuleKeys.</summary>
    string Key { get; }

    /// <summary>Etykieta w menu; null – moduł bez pozycji w menu (jego etapy pokazuje ekran Przebiegu).</summary>
    string? NavLabel { get; }

    /// <summary>Licznik przy pozycji menu (opcjonalny).</summary>
    string? NavBadge => null;

    /// <summary>Dokumentacja modułu (docs/…).</summary>
    string Doc { get; }

    /// <summary>Etapy realizowane przez moduł (G1–G3, P0–P9, Z) – docs/pipeline-fazy.md.</summary>
    IReadOnlyList<StageDescriptor> Stages => [];

    /// <summary>
    /// Wywoływane raz przy starcie aplikacji dla każdego modułu (także bez ekranu): np. dane startowe modułu
    /// w trybie w pamięci.
    /// </summary>
    void Initialize(AppServices services)
    {
    }

    /// <summary>Trasa ekranu webowego modułu (app/web/src/App.tsx), np. "import"; null – moduł bez ekranu.</summary>
    string? Route => null;

    /// <summary>
    /// Metody mostka ekranu modułu (docs/architektura.md, rozdz. 5.4) – powłoka woła raz, przy pierwszej wiadomości ekranu modułu;
    /// metody wspólne (App.GetInfo, App.Log, App.GetSettings, App.SaveSetting) dodaje powłoka.
    /// </summary>
    void RegisterScreen(BridgeRouter router, ModuleContext context)
    {
    }
}
