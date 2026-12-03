using System.IO;
using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Słowniki programu dla ekranu webowego programu (DictionaryApi) – zakładki „Słowniki programu” (grupa dictionaries) i
/// „Konfiguracja” (configuration: Źródła danych, Parametry programu). Odczyt, reguły programu (ProjectDictionaries.For
/// z kontekstem: zakres nakładki, inne programy, osoby, WP), pozycje dziedziczone Cost Category i Excel – jak
/// ProjectDetailViewModel.Dictionaries. Po zapisie – saved(kod programu, słownik), np. przebudowa tabeli struktury.
/// </summary>
public sealed class ProjectDictionaryScope(ProjectService service, Action<string, string>? saved = null) : IDictionaryScope
{
    public IReadOnlyList<DictionaryListItem> List(string? project)
    {
        var code = Code(project);
        return ProjectDictionaries.Items.Where(i => i.Stored).Select(item =>
        {
            var (rows, lastChange) = service.DictionaryState(item.Code, code);
            var spec = ProjectDictionaries.Base(item.Code);
            return new DictionaryListItem(item.Code, item.Name, spec.Description, rows.Count, lastChange.Length == 0 ? null : lastChange,
                ProjectDictionaries.Configuration.Contains(item.Code) ? "configuration" : "dictionaries", []);
        }).ToList();
    }

    /// <summary>
    /// Tabela słownika programu: wiersze programu (Cost Category – także pozycje globalne, Inherited) i listy wyboru jak
    /// ekran WPF programu (ProjectService.Lookups: osoby, kategorie WBS programu, definicje źródeł, grupy narzutowe CAS, MPK,
    /// zestawy walutowe i szablony przebiegów).
    /// </summary>
    public DictionaryTableData Load(string dictionary, string? project)
    {
        var code = Code(project);
        var item = Item(dictionary);
        var spec = ProjectDictionaries.Base(item.Code);
        var rows = service.EditableRows(item.Code, code);
        var lookups = ProjectService.Lookups(service.PersonLookups(), service.CategoryLookups(code), ProjectService.SourceOptions(service.SourceDefinitions()),
            service.BurdenGroupLookups(), GlobalDictionaries.LookupOptions(GlobalDictionaries.DepartmentRates, service.DepartmentRates()), service.RunTemplates());
        return new DictionaryTableData(spec, rows, lookups);
    }

    public SaveOutcome Save(string dictionary, string? project, IReadOnlyList<DictRow> working, IReadOnlyList<DictRow> removed, bool confirmWarnings)
    {
        var code = Code(project);
        var item = Item(dictionary);
        var outcome = service.SaveDictionary(item.Code, Context(code), working, removed, code, confirmWarnings);
        if (outcome.Status == SaveStatus.Saved)
            saved?.Invoke(code, item.Code);
        return outcome;
    }

    public string OpenTitle(string dictionary, string? project) => $"Wczytaj słownik „{Item(dictionary).Name}” programu {Code(project)}";

    /// <summary>Plik słownika: arkusz o nazwie słownika (skoroszyt pobrany z aplikacji) albo jedyny arkusz / CSV.</summary>
    public ImportPreview ReadFile(string dictionary, string? project, string path)
    {
        var code = Code(project);
        var item = Item(dictionary);
        return service.PreviewDictionary(item.Code, Context(code), path, code, ProjectService.FindSheet(path, item));
    }

    public SaveOutcome ApplyFile(string dictionary, string? project, ImportPreview preview)
    {
        var code = Code(project);
        var item = Item(dictionary);
        var outcome = service.ApplyDictionary(item.Code, Context(code), preview, code);
        if (outcome.Status == SaveStatus.Saved)
            saved?.Invoke(code, item.Code);
        return outcome;
    }

    /// <summary>Wszystkie słowniki programu w jednym skoroszycie (jak „Pobierz słowniki (Excel)” ekranu WPF).</summary>
    public (string Title, string FileName) ExportTarget(string dictionary, string? project) =>
        ("Pobierz słowniki programu", $"{Code(project)}_slowniki_programu.xlsx");

    public string Export(string dictionary, string? project, string path)
    {
        var code = Code(project);
        service.ExportDictionaries(path, code, service.Objectives(code), service.Mapping());
        return $"Zapisano {Path.GetFileName(path)} – popraw w Excelu i wczytaj ponownie (przed zapisem zobaczysz różnice).";
    }

    public IReadOnlyList<DictionaryEntryRow> History(long rowId) => service.DictionaryHistory(rowId);

    /// <summary>Definicje źródeł (Administracja) ze słownika „Źródła danych” programu – zakładka Konfiguracja, tylko odczyt.</summary>
    public IReadOnlyList<SourceDefinitionView> SourceDefinitions(string? project)
    {
        var sources = service.ProjectSources(Code(project));
        return service.SourceDefinitions().Where(d => sources.Contains(d.Code))
            .Select(d => new SourceDefinitionView(d.Code, d.Prefix, d.ReportType, d.Parser, d.Active)).ToList();
    }

    /// <summary>Konfiguracja programu: definicje źródeł programu (Projects.GetSourceDefinitions).</summary>
    public void Register(BridgeRouter router)
    {
        router.Register<ProjectCodeRequest, IReadOnlyList<SourceDefinitionView>>("Projects.GetSourceDefinitions", (request, _) =>
            Task.FromResult(SourceDefinitions(request.Code)));
        router.Register<FixTargetRequest, FixTargetView>("Projects.FixTarget", (request, _) => Task.FromResult(FixTarget(request.Dictionary)));
    }

    /// <summary>
    /// „Popraw w aplikacji” (kolumna Slownik wyniku reguły – nazwa, kod albo arkusz): słownik programu (zakładka Słowniki programu albo
    /// Konfiguracja) albo globalny (ekran Słowniki) – jak ProjectDetailViewModel.OnFixRequested; nieznany – NotFound z podpowiedzią.
    /// </summary>
    public static FixTargetView FixTarget(string? dictionary)
    {
        var name = dictionary?.Trim() ?? "";
        if (name.Length > 0 && ProjectDictionaries.Find(name) is { Stored: true } item)
            return new FixTargetView("program", item.Code, ProjectDictionaries.Configuration.Contains(item.Code) ? "configuration" : "dictionaries");
        if (name.Length > 0 && GlobalDictionaries.Find(name) is { } spec)
            return new FixTargetView("global", spec.Code, null);
        throw new BridgeException("NotFound", $"Nie ma słownika „{name}” (kolumna Slownik reguły) – popraw nazwę w regule albo otwórz słownik ręcznie.");
    }

    /// <summary>Kontekst reguł programu jak ekran WPF: nakładka i „WP i CAM” z bazy, struktura P1S z pamięci sesji.</summary>
    private ProjectDictionaryContext Context(string code) =>
        service.Context(code, service.Objectives(code), service.Rows(ProjectDictionaries.WpCam, code), service.Mapping());

    private static ProjectDictionaryItem Item(string dictionary) =>
        ProjectDictionaries.Items.FirstOrDefault(i => i.Stored && i.Code == dictionary)
        ?? throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznany słownik programu '{dictionary}'");

    private string Code(string? project)
    {
        if (string.IsNullOrWhiteSpace(project))
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak kodu programu");
        return service.Find(project.Trim())?.Code ?? throw new BridgeException("NotFound", $"Nie ma programu {project}.");
    }
}
