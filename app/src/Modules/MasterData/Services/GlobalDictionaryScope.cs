using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.MasterData.Services;

/// <summary>
/// Słowniki globalne ekranu Słowniki (F03) dla ekranu webowego (DictionaryApi) – lista i operacje jak MasterDataViewModel:
/// słowniki z listy ekranu (bez ukrytych – formuły narzutów CAS, słowniki przebiegów edytuje inny ekran), zapis z walidacją,
/// wymiana przez Excel. Parametr Project – zawsze pusty (słowniki programu – ekran programu).
/// </summary>
public sealed class GlobalDictionaryScope(DictionaryService service, bool costElements = true) : IDictionaryScope
{
    /// <summary>Słowniki narzutów CAS – „Formuły narzutów” (okno macierzy grupy × kategorie).</summary>
    public static IReadOnlySet<string> CasBurden { get; } = new HashSet<string>
    {
        GlobalDictionaries.CasPools, GlobalDictionaries.CasBurdenGroups, GlobalDictionaries.CasBurdenRates,
    };

    public IReadOnlyList<DictionaryListItem> List(string? project)
    {
        Global(project);
        return Specs.Select(spec => new DictionaryListItem(spec.Code, spec.Name, spec.Description, service.Load(spec).Count, null, "global", Actions(spec.Code)))
            .ToList();
    }

    public DictionaryTableData Load(string dictionary, string? project)
    {
        var spec = Spec(dictionary, project);
        return new DictionaryTableData(spec, service.Load(spec).Select(r => (r, false)).ToList(), service.Lookups(spec));
    }

    public SaveOutcome Save(string dictionary, string? project, IReadOnlyList<DictRow> working, IReadOnlyList<DictRow> removed, bool confirmWarnings) =>
        service.Save(Spec(dictionary, project), working, removed, confirmWarnings);

    public string OpenTitle(string dictionary, string? project) => $"Wczytaj słownik „{Spec(dictionary, project).Name}” z Excela";

    public ImportPreview ReadFile(string dictionary, string? project, string path) => service.PreviewImport(Spec(dictionary, project), path);

    public SaveOutcome ApplyFile(string dictionary, string? project, ImportPreview preview) => service.ApplyImport(Spec(dictionary, project), preview);

    public (string Title, string FileName) ExportTarget(string dictionary, string? project) =>
        ("Pobierz słownik do Excela", $"{Spec(dictionary, project).Name}.xlsx");

    public string Export(string dictionary, string? project, string path)
    {
        service.Export(Spec(dictionary, project), path);
        return $"Zapisano plik {path}.";
    }

    public IReadOnlyList<DictionaryEntryRow> History(long rowId) => service.History(rowId);

    /// <summary>Słowniki listy ekranu Słowniki (jak MasterDataViewModel.Dictionaries).</summary>
    public static IReadOnlyList<DictionarySpec> Specs { get; } = GlobalDictionaries.All.Where(spec => !spec.Hidden).ToList();

    /// <summary>Akcje szczególne słownika: hr – „Dodaj z HR”, actuals – „Uzupełnij z ACTUALS”, formulas – „Formuły narzutów”.</summary>
    private IReadOnlyList<string> Actions(string code) => code switch
    {
        GlobalDictionaries.Persons => ["hr"],
        GlobalDictionaries.CostCategory when costElements => ["actuals"],
        _ when CasBurden.Contains(code) => ["formulas"],
        _ => [],
    };

    /// <summary>Słownik z listy ekranu; inny (także ukryty) – błąd parametrów.</summary>
    public static DictionarySpec Spec(string dictionary, string? project)
    {
        Global(project);
        return Specs.FirstOrDefault(s => s.Code == dictionary)
               ?? throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Nieznany słownik '{dictionary}'");
    }

    private static void Global(string? project)
    {
        if (!string.IsNullOrEmpty(project))
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Ekran Słowniki – słowniki globalne (bez programu)");
    }
}
