using PzlEv.Modules.MasterData.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Dictionaries;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.MasterData.Services;

/// <summary>
/// „Formuły narzutów CAS” na ekranie webowym Słowniki (docs/slowniki.md, rozdz. 6.1) – jak okno WPF CasMatrixWindow /
/// CasFormulaBuilderWindow: macierz grupy narzutowe × kategorie (pule), formuła puli z klocków, kontrola na bieżąco
/// (budowa formuły, narzut zależny od samego siebie, zapętlenie w grupie), zapis wszystkich zmian razem w słowniku
/// „Formuły narzutów CAS” (historia, walidacja słownika, wykrycie równoczesnej zmiany):
/// <list type="bullet">
/// <item>CasFormulas.Get – pule, grupy i ich formuły;</item>
/// <item>CasFormulas.Check – formuły grupy po zmianie: formuła do czytania i problem każdego pola;</item>
/// <item>CasFormulas.Save – zmiany pól (klocki albo null – pula nienaliczana); pole z problemem – bez zapisu.</item>
/// </list>
/// Ekran przechowuje tylko klocki i kursor edycji; reguły formuł – tutaj (CasFormula, CasBurden).
/// </summary>
public sealed class CasFormulasApi(DictionaryService service)
{
    public const string Cycle = "narzut zależy od samego siebie (zapętlenie formuł)";

    private static DictionarySpec FormulasSpec => GlobalDictionaries.Get(GlobalDictionaries.CasBurdenFormulas);

    public void Register(BridgeRouter router)
    {
        router.Register("CasFormulas.Get", _ => Task.FromResult(Load("")));
        router.Register<CasCheckRequest, IReadOnlyList<CasCellView>>("CasFormulas.Check", (request, _) =>
        {
            var pools = Pools();
            var formulas = (request.Formulas ?? []).Where(f => f.Tokens is not null)
                .GroupBy(f => f.Pool).ToDictionary(g => g.Key, g => Parse(g.First().Tokens));
            return Task.FromResult(Cells(formulas, pools));
        });
        router.Register<CasSaveRequest, CasSaveResult>("CasFormulas.Save", (request, _) => Task.FromResult(Save(request.Changes ?? [])));
    }

    public CasFormulasView Load(string message)
    {
        var pools = Pools();
        var groups = CasBurden.GroupsFrom(service.Load(GlobalDictionaries.Get(GlobalDictionaries.CasBurdenGroups)), service.Load(FormulasSpec));
        return View(pools, groups, message);
    }

    public CasSaveResult Save(IReadOnlyList<CasChangeInput> changes)
    {
        if (changes.Count == 0)
            return new CasSaveResult(SaveStatus.NoChanges, "Brak zmian formuł.", null);
        var pools = Pools();
        var groups = CasBurden.GroupsFrom(service.Load(GlobalDictionaries.Get(GlobalDictionaries.CasBurdenGroups)), service.Load(FormulasSpec));
        var known = pools.Select(p => p.Id).ToHashSet();
        var list = changes.Select(c =>
        {
            if (!groups.Any(g => g.Id == c.Group))
                throw new BridgeException("Stale", "Grupy narzutowej nie ma już w słowniku – odśwież formuły.");
            if (!known.Contains(c.Pool))
                throw new BridgeException("Stale", "Kategorii narzutu nie ma już w słowniku – odśwież formuły.");
            return new CasBurden.Change(c.Group, c.Pool, c.Tokens is null ? null : Parse(c.Tokens));
        }).ToList();

        // Jak macierz WPF: pole z problemem (w grupach po zmianach) blokuje zapis.
        foreach (var group in groups)
        {
            var formulas = group.Formulas.ToDictionary(f => f.Key, f => f.Value);
            foreach (var change in list.Where(c => c.Group == group.Id))
                if (change.Tokens is null)
                    formulas.Remove(change.Pool);
                else
                    formulas[change.Pool] = change.Tokens;
            if (Cells(formulas, pools).FirstOrDefault(c => c.Problem is not null) is { } bad)
                return new CasSaveResult(SaveStatus.Rejected,
                    $"Grupa {group.Name}, kategoria {pools.First(p => p.Id == bad.Pool).Name}: {bad.Problem} – popraw formułę przed zapisem.", null);
        }

        var (working, removed) = CasBurden.Apply(service.Load(FormulasSpec), list);
        var outcome = service.Save(FormulasSpec, working, removed, confirmWarnings: true);
        if (outcome.Status is SaveStatus.Saved or SaveStatus.NoChanges)
            return new CasSaveResult(outcome.Status, outcome.Message, Load(outcome.Message));
        var first = outcome.Issues.Where(i => i.Level == CheckLevel.Error).Take(3).Select(i => i.Message);
        return new CasSaveResult(outcome.Status, $"{outcome.Message} {string.Join("; ", first)}".Trim(), null);
    }

    private IReadOnlyList<CasBurden.Pool> Pools() => CasBurden.PoolsFrom(service.Load(GlobalDictionaries.Get(GlobalDictionaries.CasPools)));

    // ---------- bez stanu (testy) ----------

    public static CasFormulasView View(IReadOnlyList<CasBurden.Pool> pools, IReadOnlyList<CasBurden.Group> groups, string message)
    {
        if (message.Length == 0)
            message = groups.Count == 0 ? "Brak grup – dodaj grupy w słowniku „Grupy narzutowe CAS”."
                : pools.Count == 0 ? "Brak kategorii – dodaj kategorie w słowniku „Kategorie narzutu CAS”." : "";
        return new CasFormulasView(
            pools.Select(p => new CasPoolView(p.Id, p.Name, p.IsFccom)).ToList(),
            groups.OrderBy(g => g.Name, StringComparer.CurrentCulture)
                .Select(g => new CasGroupView(g.Id, g.Name, g.Description ?? "", Cells(g.Formulas, pools))).ToList(),
            message);
    }

    /// <summary>
    /// Pola grupy z formułą (pule ze słownika, w kolejności kolumn): klocki, formuła do czytania, problem – narzut puli we
    /// własnej formule, zapętlenie przez inne pule, błąd budowy (CasFormula.Error, kategoria usunięta).
    /// </summary>
    public static IReadOnlyList<CasCellView> Cells(IReadOnlyDictionary<long, IReadOnlyList<CasFormula.Token>> formulas, IReadOnlyList<CasBurden.Pool> pools)
    {
        var names = pools.ToDictionary(p => p.Id, p => p.Name);
        var known = names.Keys.ToHashSet();
        var cycles = CasBurden.Cycles(formulas);
        return pools.Where(p => formulas.ContainsKey(p.Id)).Select(p =>
        {
            var tokens = formulas[p.Id];
            var own = tokens.Any(t => t.Kind == CasFormula.Kind.Pool && t.Id == p.Id);
            var problem = own ? new CasFormulaDraft(p.Id, tokens).Error(known)
                : cycles.Contains(p.Id) ? Cycle
                : CasFormula.Error(tokens, known);
            return new CasCellView(p.Id, tokens.Select(t => t.Code).ToList(),
                CasFormula.Display(tokens, id => names.TryGetValue(id, out var n) ? n : "(kategoria usunięta)"), problem);
        }).ToList();
    }

    /// <summary>Klocki z ekranu (zapis słownika); nieznany klocek – błąd parametrów.</summary>
    public static IReadOnlyList<CasFormula.Token> Parse(IReadOnlyList<string>? tokens) =>
        CasFormula.Parse(string.Join(" ", tokens ?? [])) is { } parsed && parsed.Count == (tokens?.Count ?? 0)
            ? parsed
            : throw new BridgeException(BridgeErrorCodes.InvalidParams, "Nieznany klocek formuły");
}
