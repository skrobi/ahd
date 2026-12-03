using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Hr;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.MasterData.Services;

/// <summary>
/// Metody mostka ekranu webowego Słowniki poza tabelą słownika (DictionaryApi) – akcje szczególne jak MasterDataViewModel:
/// <list type="bullet">
/// <item>Dictionaries.SearchPersons / AddPersons – „Dodaj z HR” (słownik Osoby): szukanie pracowników PZLHRPROD, wybrane osoby
/// trafiają do podglądu jak przy wczytaniu z Excela (same nowe osoby, nic nie jest zmieniane ani usuwane);</item>
/// <item>Dictionaries.FillFromActuals – „Uzupełnij z ACTUALS” (Cost Category): cost elementy ostatniego importu ACTUALS,
/// których nie ma w słowniku – podgląd;</item>
/// <item>Dictionaries.EditFormulas – „Formuły narzutów” (okno WPF macierzy grupy × kategorie, edytor formuły z klocków);</item>
/// <item>Dictionaries.OpenP1s – „Struktura P1S (PZLPROD)” (okno WPF z drzewem LOG.WBS, tylko do odczytu).</item>
/// </list>
/// Okna WPF otwiera moduł (wątek okna); ekran dostaje tylko wynik.
/// </summary>
public sealed class MasterDataApi(
    DictionaryService service,
    DictionaryApi dictionaries,
    IHrSource? hr,
    ICostElementSource? costElements,
    Func<bool>? editFormulas = null,
    Action? openP1s = null)
{
    private readonly object _hrLock = new();
    private IReadOnlyList<HrPerson>? _persons;

    public const string NoHr = "Brak połączenia z PZLHRPROD – dodaj sekcję PzlHrProd w pzl-ev.json (Environments.<Env>.PzlHrProd: Server, Database, Schema).";

    private static DictionarySpec Persons => GlobalDictionaries.Get(GlobalDictionaries.Persons);

    public void Register(BridgeRouter router)
    {
        router.Register<PersonSearchRequest, PersonSearchResult>("Dictionaries.SearchPersons", (request, _) =>
        {
            if (hr is null)
                return Task.FromResult(new PersonSearchResult(false, NoHr, []));
            var existing = Existing(service.Load(Persons));
            var found = GlobalDictionaries.SearchPersons(HrPersons(), request.Text ?? "")
                .Select(p => Candidate(p, existing.Contains(p.Usrid) ? "już w słowniku" : null))
                .ToList();
            return Task.FromResult(new PersonSearchResult(true, null, found));
        });
        router.Register<PersonAddRequest, DictionaryPreviewView>("Dictionaries.AddPersons", (request, _) =>
        {
            if (hr is null)
                throw new BridgeException("Unavailable", NoHr);
            var wanted = (request.Usrids ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var picked = HrPersons().Where(p => wanted.Contains(p.Usrid)).ToList();
            if (picked.Count == 0)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, "Nie wybrano osób do dodania.");
            var spec = Persons;
            var (rows, added) = GlobalDictionaries.PersonsWithAdded(service.Load(spec), picked);
            var preview = service.PreviewRows(spec, rows, "PZLHRPROD HR.ORG");
            return Task.FromResult(dictionaries.Preview(spec.Code, null, preview, "Dane z HR",
                preview.HasErrors ? null : $"Nowe osoby z HR: {added} – sprawdź i zatwierdź wczytanie."));
        });
        router.Register<DictionaryRequest, DictionaryPreviewView>("Dictionaries.FillFromActuals", (request, _) =>
        {
            var spec = GlobalDictionaryScope.Spec(request.Dictionary, request.Project);
            if (spec.Code != GlobalDictionaries.CostCategory)
                throw new BridgeException(BridgeErrorCodes.InvalidParams, "„Uzupełnij z ACTUALS” – tylko słownik Cost Category");
            if (costElements is null)
                throw new BridgeException("Unavailable", "Odczyt cost elementów ACTUALS jest niedostępny.");
            var elements = costElements.CostElements();
            var (rows, added) = GlobalDictionaries.CostCategoryWithActuals(service.Load(spec), elements);
            var preview = service.PreviewRows(spec, rows, "ACTUALS – ostatni import");
            var message = preview.HasErrors ? null : added == 0
                ? $"Wszystkie cost elementy z ACTUALS ({elements.Count}) są już w słowniku."
                : $"Nowe cost elementy z ACTUALS: {added} (z {elements.Count}) – zatwierdź wczytanie, potem uzupełnij Cost Category i „Rozliczeniowy”.";
            return Task.FromResult(dictionaries.Preview(spec.Code, null, preview, "ACTUALS", message));
        });
        router.Register("Dictionaries.EditFormulas", _ =>
        {
            if (editFormulas is null)
                throw new BridgeException("Unavailable", "Okno formuł narzutów niedostępne na tym ekranie.");
            var saved = editFormulas();
            return Task.FromResult(new DictionaryActionResult(saved, saved ? "Formuły narzutów CAS zapisane." : "Formuły narzutów bez zmian."));
        });
        router.Register("Dictionaries.OpenP1s", _ =>
        {
            if (openP1s is null)
                throw new BridgeException("Unavailable", "Podgląd struktury P1S niedostępny na tym ekranie.");
            openP1s();
            return Task.FromResult(new DictionaryActionResult(true, "Otwarto strukturę P1S (PZLPROD)."));
        });
    }

    /// <summary>Pracownicy z PZLHRPROD – czytani raz na ekran (jak okno WPF „Dodaj z HR”).</summary>
    private IReadOnlyList<HrPerson> HrPersons()
    {
        lock (_hrLock)
        {
            return _persons ??= hr!.Persons();
        }
    }

    private static HashSet<string> Existing(IEnumerable<DictRow> rows) =>
        rows.Select(r => r["USRID"]).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Wynik szukania jak PersonResult okna WPF: szczegóły – PERNR, USRID, e-mail, dział.</summary>
    public static PersonCandidate Candidate(HrPerson person, string? blocked) =>
        new(person.Usrid, person.FullName,
            string.Join(" · ", new[] { person.Pernr, person.Usrid, person.Email, person.DepartmentShort }.Where(v => v.Length > 0)), blocked);
}
