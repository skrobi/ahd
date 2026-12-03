using PzlEv.Modules.Runs.Data;
using PzlEv.Modules.Runs.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Runs.Services;

/// <summary>
/// Metody mostka ekranu webowego Przebiegi (docs/pipeline-fazy.md, rozdz. 4.1): RunTemplates.Get (szablony,
/// reguły, programy do testu, klocki), RunTemplates.Save, RunTemplates.Delete, RunTemplates.CreateStarters, RunRules.Check (kontrola
/// zapytania przy edycji), RunRules.Save, RunRules.Delete, RunRules.Test. Zapis, historia i walidacja – RunTemplateService.
/// </summary>
public sealed class RunTemplatesApi(RunTemplateService service, IRunStore store)
{
    public const string NewRuleSql = "SELECT ElementWBS, SUM(Kwota) AS Saldo\nFROM biezace\nGROUP BY ElementWBS\nHAVING SUM(Kwota) < -1\nORDER BY SUM(Kwota)";

    public void Register(BridgeRouter router)
    {
        router.Register("RunTemplates.Get", ct => Task.Run(() => Get(), ct));
        router.Register<RunTemplateSaveRequest, RunSaveResult>("RunTemplates.Save", (r, ct) => Task.Run(() => Save(r), ct));
        router.Register<RunTemplateCodeRequest, RunSaveResult>("RunTemplates.Delete", (r, ct) => Task.Run(() => Result(service.Delete(r.Code)), ct));
        router.Register("RunTemplates.CreateStarters", ct => Task.Run(() => new RunSaveResult(true, [], service.CreateStarters()), ct));
        router.Register<RunRuleInput, RunRuleCheck>("RunRules.Check", (r, ct) => Task.FromResult(Check(r)));
        router.Register<RunRuleSaveRequest, RunSaveResult>("RunRules.Save", (r, ct) => Task.Run(() => SaveRule(r), ct));
        router.Register<RunRuleNameRequest, RunSaveResult>("RunRules.Delete", (r, ct) => Task.Run(() => DeleteRule(r.Name), ct));
        router.Register<RunRuleTestRequest, RunRuleTestView>("RunRules.Test", (r, ct) => Task.Run(() => Test(r), ct));
    }

    public RunTemplatesView Get()
    {
        var (rules, starters) = service.Rules();
        var templates = service.Load();
        return new RunTemplatesView(
            templates.Select(t => new RunTemplateView(t.Definition.Code, t.Definition.ProjectType, t.IsActive, t.Definition.Description ?? "", t.Programs,
                t.Definition.Steps.OrderBy(s => s.No).Select(View).ToList(), t.Definition.Id)).ToList(),
            rules.Select(View).ToList(),
            starters,
            RunDefinitions.Starters.Any(s => templates.All(t => !string.Equals(t.Definition.Code, s.Code, StringComparison.OrdinalIgnoreCase))),
            store.Projects(),
            RunRules.ProjectTypes,
            RunRules.Levels,
            RunGates.All,
            RunConditions.All,
            [.. RunRules.Tables, .. RunRules.Parameters, RunRules.ResultColumns],
            Palette,
            [.. RunDefinitions.FixedSteps.Select(View),
             View(new RunStepDefinition(3, RunRules.ActualsArea, RunActions.Checks, RunGates.Confirm, false, [])),
             View(RunDefinitions.ActualsApproval(4)),
             View(new RunStepDefinition(5, "Zatwierdzenie analityka", RunActions.Approval, RunGates.Confirm, true, [], ApprovalDescription))],
            NewRuleSql,
            new RunActionNames(RunActions.Import, RunActions.Pin, RunActions.Checks, RunActions.Approval, RunActions.ApproveActuals, RunActions.ApproveEtc,
                RunActions.Reconcile, RunActions.ClosePeriod, RunActions.StartEtc));
    }

    private const string ApprovalDescription = "Analityk zatwierdza wynik przebiegu (komentarz w dzienniku).";

    /// <summary>Klocki edytora szablonu (jak przyciski „+ …” ekranu WPF).</summary>
    private static IReadOnlyList<RunPaletteItem> Palette { get; } =
    [
        new("checks", "Etap walidacji", "Etap z zaznaczonymi regułami walidacji (bramka: ERROR zatrzymuje, WARNING – potwierdzenie albo informacja)",
            View(new RunStepDefinition(0, "Walidacja", RunActions.Checks, RunGates.Confirm, false, [])), false),
        new("approval", "Zatwierdzenie", "Etap, na którym przebieg czeka na zatwierdzenie analityka z komentarzem",
            View(new RunStepDefinition(0, "Zatwierdzenie", RunActions.Approval, RunGates.Confirm, true, [], ApprovalDescription)), false),
        new("actuals", "Zatwierdzenie ACTUALS", "Klocek systemowy (najwyżej jeden): analityk zatwierdza dane ACTUALS przebiegu – od zatwierdzenia struktura programu pokazuje koszty z tego przebiegu",
            View(RunDefinitions.ActualsApproval(0)), true),
        new("start-etc", "Uruchomienie ETC", "Klocek systemowy (najwyżej jeden, przed Zatwierdzeniem ETC): e-mail do CAM-ów o wprowadzeniu estymacji ETC w cyklu (lista WP, termin), potem przebieg czeka, aż CAM-owie wyślą estymacje – brakujące można pominąć z komentarzem; warunek – cykl estymacji (jak w Zatwierdzeniu ETC)",
            View(RunDefinitions.EtcStart(0)), true),
        new("etc", "Zatwierdzenie ETC", "Klocek systemowy (najwyżej jeden): Finanse zatwierdzają ETC wprowadzone przez CAM-ów – powiadomienie CAM-ów z zaległościami, zatwierdź / zwróć / otwórz ponownie, akceptacja z komentarzem; warunek wyznacza cykl estymacji (każdy przebieg – tygodniowy, przebieg zamykający – miesięczny)",
            View(RunDefinitions.EtcApproval(0)), true),
        new("reconcile", "Łączenie źródeł", "Klocek systemowy (najwyżej jeden): koszt uruchomienia przypisany do WP, CAM i Cost Category jak w strukturze programu, suma kontrolna; koszt bez przypisania – w środku okresu ostrzeżenie (potwierdzenie „Kontynuuj bez tych elementów”), w przebiegu zamykającym błąd",
            View(RunDefinitions.Reconciliation(0)), true),
        new("close", "Zamknięcie okresu", "Klocek systemowy (najwyżej jeden, ostatni etap; tylko przebieg zamykający): analityk zatwierdza zamknięcie okresu z komentarzem – uruchomienie zostaje zamrożone (tylko do odczytu, bez nowych uruchomień w tym tygodniu); „Otwórz zamknięcie” z komentarzem zdejmuje blokadę",
            View(RunDefinitions.PeriodClose(0)), true),
    ];

    /// <summary>
    /// Zapis szablonu: nowy – nazwa nie może być zajęta; zapisany (Template.Id) – nazwę można zmienić (nie na nazwę innego szablonu),
    /// programy wskazują szablon identyfikatorem, więc zostają przy nim; etapy numerowane po kolei (jak kafelki).
    /// </summary>
    public RunSaveResult Save(RunTemplateSaveRequest request)
    {
        var input = request.Template;
        var code = (input.Code ?? "").Trim();
        var templates = service.Load();
        string? previous = null;
        if (!request.IsNew && input.Id is { } id)
        {
            var current = templates.FirstOrDefault(t => t.Definition.Id == id);
            if (current is null)
                return new RunSaveResult(false, [], "Szablonu nie ma już w bazie (usunięty?) – odśwież ekran.");
            previous = current.Definition.Code;
        }
        if ((request.IsNew || !string.Equals(previous ?? code, code, StringComparison.OrdinalIgnoreCase))
            && templates.Any(t => string.Equals(t.Definition.Code, code, StringComparison.OrdinalIgnoreCase)))
            return new RunSaveResult(false, [], $"Szablon „{code}” już jest – zmień nazwę.");
        var description = (input.Description ?? "").Trim();
        var definition = new RunDefinition(code, string.IsNullOrWhiteSpace(input.ProjectType) ? RunRules.AllTypes : input.ProjectType,
            [.. (input.Steps ?? []).Select((s, i) => Step(s, i + 1))], description.Length == 0 ? null : description);
        return Result(service.Save(definition, input.IsActive, previous));
    }

    /// <summary>
    /// Etap z kafelka: bramka WARNING tylko w walidacji (Łączenie źródeł i Uruchomienie ETC – potwierdzenie, inne – informacja),
    /// klocki zatwierdzeń zawsze z zatwierdzeniem, reguły tylko w walidacji, warunek – Uruchomienie / Zatwierdzenie ETC (Zamknięcie okresu –
    /// przebieg zamykający), Uruchomienie ETC zawsze z powiadomieniem CAM-ów.
    /// </summary>
    public static RunStepDefinition Step(RunStepInput s, int no)
    {
        var action = s.Action ?? RunActions.Checks;
        var checks = action == RunActions.Checks;
        var approvalAction = action is RunActions.Approval or RunActions.ApproveActuals or RunActions.ApproveEtc or RunActions.ClosePeriod;
        var hasCondition = RunActions.HasCondition(action);
        var description = (s.Description ?? "").Trim();
        return new RunStepDefinition(no, (s.Name ?? "").Trim(), action,
            checks ? s.WarningGate ?? RunGates.Confirm : action is RunActions.Reconcile or RunActions.StartEtc ? RunGates.Confirm : RunGates.Info,
            approvalAction || s.Approval && action != RunActions.StartEtc,
            checks ? [.. (s.Rules ?? []).Select(r => new RunElementSetting(r))] : [],
            description.Length == 0 ? null : description,
            hasCondition ? s.Condition ?? RunConditions.Always : action == RunActions.ClosePeriod ? RunConditions.Closing : RunConditions.Always,
            action == RunActions.StartEtc || hasCondition && s.Notify);
    }

    public static RunRuleCheck Check(RunRuleInput input)
    {
        var name = (input.Name ?? "").Trim();
        var error = name.Length == 0 ? "Nazwa reguły pusta" : name.Length > 200 ? "Nazwa reguły – najwyżej 200 znaków" : RunRules.Check(input.Sql) ?? "";
        return new RunRuleCheck(error, RunRules.TablesUsed(input.Sql));
    }

    /// <summary>
    /// Zapis reguły (jak „Zapisz regułę” ekranu WPF): cały słownik „Reguły walidacji” – zapisane reguły i ta (zastępuje Original albo dochodzi);
    /// reguły startowe – wszystkie trafiają do słownika.
    /// </summary>
    public RunSaveResult SaveRule(RunRuleSaveRequest request)
    {
        var check = Check(request.Rule);
        if (check.Error.Length > 0)
            return new RunSaveResult(false, [], $"Reguła nie zapisana – {check.Error}.");
        var rule = Rule(request.Rule);
        var current = service.Rules().Rules;
        var index = request.Original is null ? -1 : current.ToList().FindIndex(r => Same(r.Name, request.Original));
        if (current.Where((r, i) => i != index).Any(r => Same(r.Name, rule.Name)))
            return new RunSaveResult(false, [], $"Reguła „{rule.Name}” już jest – zmień nazwę.");
        var rules = current.ToList();
        if (index >= 0)
            rules[index] = rule;
        else
            rules.Add(rule);
        return Rules(rules);
    }

    /// <summary>Usunięcie reguły (historia zostaje); reguła zaznaczona w szablonach – odmowa.</summary>
    public RunSaveResult DeleteRule(string name)
    {
        var used = service.Load().Where(t => t.Definition.Steps.Any(s => s.Elements.Any(e => Same(e.Element, name)))).Select(t => t.Definition.Code).ToList();
        if (used.Count > 0)
            return new RunSaveResult(false, [], $"Reguła jest zaznaczona w szablonach: {string.Join(", ", used)} – najpierw odznacz ją w etapach.");
        return Rules(service.Rules().Rules.Where(r => !Same(r.Name, name)).ToList());
    }

    public RunRuleTestView Test(RunRuleTestRequest request)
    {
        var rule = Rule(request.Rule);
        var test = service.TestRule(rule, request.Project);
        if (test.Result.Error is { } error)
            return new RunRuleTestView([], [], [], test.Note, error);
        return new RunRuleTestView(test.Result.Columns.Select(c => c.Name).ToList(),
            test.Result.Rows.Select(row => (IReadOnlyList<string>)row.Select(v => v is null ? "" : RunRules.Format(v)).ToList()).ToList(),
            test.Descriptions,
            test.Note + (test.UnknownColumns.Count == 0 ? "" : $" Opis wyniku – nieznane kolumny: {string.Join(", ", test.UnknownColumns.Select(c => $"{{{c}}}"))}."),
            null);
    }

    private RunSaveResult Rules(IReadOnlyList<RunRule> rules)
    {
        var outcome = service.SaveRules(rules);
        return outcome.Status switch
        {
            SaveStatus.Saved => new RunSaveResult(true, outcome.Issues, outcome.Message),
            SaveStatus.NoChanges => new RunSaveResult(true, outcome.Issues, "Bez zmian."),
            _ => new RunSaveResult(false, outcome.Issues.Where(i => i.Level == CheckLevel.Error).Take(5).ToList(), outcome.Message),
        };
    }

    private static RunSaveResult Result(SaveOutcome outcome) =>
        new(outcome.Status is SaveStatus.Saved or SaveStatus.NoChanges, outcome.Issues, outcome.Message);

    private static RunRule Rule(RunRuleInput r) =>
        new((r.Name ?? "").Trim(), RunRules.LevelOf(r.Level) ?? CheckLevel.Warning, r.IsActive, (r.Sql ?? "").Trim(), Blank(r.ResultTemplate), Blank(r.Description));

    private static RunRuleEditView View(RunRule r)
    {
        var input = new RunRuleInput(r.Name, RunRules.LevelText(r.Level), r.IsActive, r.Sql, r.ResultTemplate, r.Description);
        var check = Check(input);
        return new RunRuleEditView(r.Name, RunRules.LevelText(r.Level), r.IsActive, r.Sql, r.ResultTemplate ?? "", r.Description ?? "", check.Tables, check.Error);
    }

    private static RunStepView View(RunStepDefinition s) =>
        new(s.Name, s.Action, s.WarningGate, s.Approval, s.Description ?? "", s.Condition, s.Notify,
            s.Elements.Where(e => e.Active).Select(e => e.Element.Trim()).ToList(), RunDefinitions.IsFixed(s.Action));

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
