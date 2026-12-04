using PzlEv.Modules.Administration.Data;
using PzlEv.Modules.Administration.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Ui;
using PzlEv.Shared.Utils.Ui.Dialogs;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Administration;

/// <summary>
/// Administracja (F08): definicje źródeł, parsery i lokalizacje RABIT. Ekran webowy (React, trasa „administration”).
/// Role i grupy AD – później.
/// </summary>
public sealed class AdministrationModule : IModule
{
    private SourceConfigService? _service;

    public string Key => ModuleKeys.Administration;

    public string? NavLabel => "Administracja";

    public string Doc => "docs/funkcjonalnosc.md (F08), docs/zrodla-danych.md (rozdz. 2–3), docs/uprawnienia.md";

    // Magazyn danych: baza MS SQL środowiska (Sql*Store); dane startowe – migracja sql/mssql/002_dane_startowe.sql.
    public void Initialize(AppServices services)
    {
        var service = _service = new SourceConfigService(new SqlSourceConfigStore(services.Sql, services.Clock, services.User), services.Journal);
        services.Contracts.Register<ISourceDefinitionEditor>(new SourceDefinitionEditor(service));
    }

    /// <summary>Okno nowej definicji źródła na ekranie programu – metody Admin.Get i Admin.SaveDefinition.</summary>
    private sealed class SourceDefinitionEditor(SourceConfigService service) : ISourceDefinitionEditor
    {
        public void Register(BridgeRouter router) => new AdministrationApi(service).RegisterDefinitionEditor(router);
    }

    public string? Route => "administration";

    public void RegisterScreen(BridgeRouter router, ModuleContext context)
    {
        var dialogs = new FileDialogs();
        new AdministrationApi(_service!, title => UiThread.Invoke(() => dialogs.OpenExcel(title))).Register(router);
    }
}
