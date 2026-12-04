using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Modules.MasterData.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Ui;
using PzlEv.Shared.Utils.Ui.Dialogs;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.MasterData;

/// <summary>
/// Słowniki globalne (F03, G3): edycja z historią i walidacją, wymiana przez Excel. Ekran webowy (React, trasa
/// „dictionaries”: DictionaryApi z GlobalDictionaryScope, akcje szczególne – MasterDataApi, „Formuły narzutów” – CasFormulasApi,
/// „Struktura P1S” – P1sApi).
/// </summary>
public sealed class MasterDataModule : IModule
{
    private IDictionaryStore? _store;

    public string Key => ModuleKeys.MasterData;

    public string? NavLabel => "Słowniki";

    public string Doc => "docs/slowniki.md, docs/pipeline-fazy.md (G3)";

    public IReadOnlyList<StageDescriptor> Stages { get; } =
    [
        new("G3", "Utrzymanie słowników", "Faza globalna", StageScope.Global, CanAutoRun: false),
    ];

    // Magazyn danych: baza MS SQL środowiska (Sql*Store); dane startowe – migracja sql/mssql/002_dane_startowe.sql.
    public void Initialize(AppServices services) => _store = new SqlDictionaryStore(services.Sql, services.Clock, services.User, GlobalDictionaries.Tables);

    public string? Route => "dictionaries";

    public void RegisterScreen(BridgeRouter router, ModuleContext context)
    {
        var service = new DictionaryService(_store!, context.Services.Journal);
        var hr = context.Services.PzlHrProd is { } hrDb ? new SqlHrSource(hrDb) : null;
        var costElements = new SqlCostElementSource(context.Services.Sql);
        var pzlProd = context.Services.PzlProd is { } prod ? new SqlPzlProdSource(prod) : null;
        var dialogs = new FileDialogs();
        var api = new DictionaryApi(new GlobalDictionaryScope(service), new DictionaryUi(
            (title, file) => UiThread.Invoke(() => dialogs.SaveExcel(title, file)),
            title => UiThread.Invoke(() => dialogs.OpenExcel(title))));
        api.Register(router);
        new MasterDataApi(service, api, hr, costElements).Register(router);
        new CasFormulasApi(service).Register(router);
        new P1sApi(pzlProd).Register(router);
    }
}
