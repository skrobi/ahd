using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Ui;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Notifications;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Runs;

/// <summary>
/// Przebiegi (F06): ekran Przebiegi – szablony przebiegów (etapy w kafelkach) i reguły walidacji w SQL – ekran webowy (trasa „runs”,
/// RunTemplatesApi). Przebieg programu uruchamia i analizuje ekran programu – szczegóły przebiegu (IRunPanels), przebieg w tle
/// (IRunLauncher, po zakończeniu powiadomienie Windows), ekran „Zmiany ACWP” (IAcwpChanges).
/// Kroki i etapy P3–P9, Z – do implementacji (F5–F9).
/// </summary>
public sealed class RunsModule : IModule
{
    public string Key => ModuleKeys.Runs;

    public string? NavLabel => "Przebiegi";

    public string Doc => "docs/pipeline-fazy.md (rozdz. 4), docs/funkcjonalnosc.md (F06)";

    public IReadOnlyList<StageDescriptor> Stages { get; } =
    [
        new("P0", "Uruchomienie", "Przygotowanie przebiegu", StageScope.Run, CanAutoRun: true),
        new("P1", "Przypięcie stanu", "Przygotowanie przebiegu", StageScope.Run, CanAutoRun: true),
        new("P2", "Walidacja", "Walidacja", StageScope.Run, CanAutoRun: true),
        new("Z", "Zamknięcie okresu", "Zamrożenie", StageScope.Run, CanAutoRun: false),
    ];

    /// <summary>Kontrakty IRunLauncher (przebieg programu w tle), IRunPanels (szczegóły przebiegu) i IAcwpChanges dla ekranu programu.</summary>
    public void Initialize(AppServices services)
    {
        var store = _store = new SqlRunStore(services.Sql);
        ISourceImport? Imports() => services.Contracts.Get<ISourceImport>();
        IProjectProcessSource? Processes() => services.Contracts.Get<IProjectProcessSource>();
        ICamReview? Cams() => services.Contracts.Get<ICamReview>();
        ICostAssignment? Costs() => services.Contracts.Get<ICostAssignment>();
        var launcher = new RunLauncher(new RunService(store, services, Imports, Processes, Cams, Costs), store, Imports, UiThread.Post,
            notice => WindowsNotification.Show(notice.Title, notice.Text, notice.Warning, notice.Error));
        services.Contracts.Register<IRunLauncher>(launcher);
        services.Contracts.Register<IAcwpChanges>(new AcwpChangesLauncher(store, Processes));
        services.Contracts.Register<IRunPanels>(new RunPanels(store, launcher, Cams));
        _dictionaries = new SqlDictionaryStore(services.Sql, services.Clock, services.User, GlobalDictionaries.Tables);
    }

    private SqlRunStore? _store;
    private SqlDictionaryStore? _dictionaries;

    public string? Route => "runs";

    public void RegisterScreen(BridgeRouter router, ModuleContext context)
    {
        var dictionaries = new DictionaryService(_dictionaries!, context.Services.Journal);
        var templates = new RunTemplateService(dictionaries, _store!);
        new RunTemplatesApi(templates, _store!).Register(router);
    }
}
