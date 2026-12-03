using System.Windows;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Modules.MasterData.Services;
using PzlEv.Modules.MasterData.ViewModels;
using PzlEv.Modules.MasterData.Views;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Ui.Dialogs;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Web;

namespace PzlEv.Modules.MasterData;

/// <summary>
/// Słowniki globalne (F03, G3): edycja z historią i walidacją, wymiana przez Excel. Ekran webowy (React, trasa
/// „dictionaries”: DictionaryApi z GlobalDictionaryScope, akcje szczególne – MasterDataApi, „Formuły narzutów” – CasFormulasApi,
/// „Struktura P1S” – P1sApi); pzl-ev.json WebUi.LegacyScreens = [ "master-data" ] – dotychczasowy ekran WPF.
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

    public FrameworkElement CreateView(ModuleContext context)
    {
        var service = new DictionaryService(_store!, context.Services.Journal);
        var hr = context.Services.PzlHrProd is { } hrDb ? new SqlHrSource(hrDb) : null;
        var costElements = new SqlCostElementSource(context.Services.Sql);
        var pzlProd = context.Services.PzlProd is { } prod ? new SqlPzlProdSource(prod) : null;
        if (context.Services.Config.Web.UsesLegacy(Key))
            return new MasterDataView
            {
                DataContext = new MasterDataViewModel(service, new FileDialogs(), hr, costElements, pzlProd)
                {
                    PickPersons = PersonPickerWindow.Pick,
                    EditCasFormulas = () => CasMatrixWindow.Edit(service),
                },
            };

        var dialogs = new FileDialogs();
        var dispatcher = Application.Current.Dispatcher;
        var api = new DictionaryApi(new GlobalDictionaryScope(service), new DictionaryUi(
            (title, file) => dispatcher.Invoke(() => dialogs.SaveExcel(title, file)),
            title => dispatcher.Invoke(() => dialogs.OpenExcel(title))));
        var extra = new MasterDataApi(service, api, hr, costElements);
        var formulas = new CasFormulasApi(service);
        var p1s = new P1sApi(pzlProd);
        var web = WebScreen.Create(context, Key, "dictionaries", router =>
        {
            api.Register(router);
            extra.Register(router);
            formulas.Register(router);
            p1s.Register(router);
        });
        // „Popraw w aplikacji” przy wyniku kontroli przebiegu (INavigator z parametrem DictionaryLink) – słownik z filtrem tabeli.
        web.DataContext = new WebNavigationTarget(parameter =>
        {
            if (parameter is DictionaryLink link && GlobalDictionaries.Find(link.Dictionary) is { Hidden: false } spec)
                api.Open(spec.Code, link.Filter);
        });
        return web;
    }
}
