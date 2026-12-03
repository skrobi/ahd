using PzlEv.Modules.Runs.Data;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Pipeline;

namespace PzlEv.Modules.Runs.Models;

// Ekran webowy Przebiegi (Services/RunTemplatesApi, metody RunTemplates.* i RunRules.*) – to, co dotąd ekran WPF (RunsView):
// szablony przebiegów z etapami w kafelkach i reguły walidacji w SQL z testem na programie.

/// <summary>Reguła walidacji: pola, użyte tabele danych uruchomienia i błąd zapytania (pusty – zapytanie dopuszczalne).</summary>
public sealed record RunRuleEditView(string Name, string Level, bool IsActive, string Sql, string ResultTemplate, string Description, IReadOnlyList<string> Tables, string Error);

/// <summary>Etap szablonu: Rules – nazwy zaznaczonych reguł (etap walidacji); Fixed – klocek predefiniowany (import, przypięcie stanu).</summary>
public sealed record RunStepView(string Name, string Action, string WarningGate, bool Approval, string Description, string Condition, bool Notify,
    IReadOnlyList<string> Rules, bool Fixed);

/// <summary>Szablon na ekranie: Id – identyfikator (programy wskazują szablon identyfikatorem – nazwę można zmienić).</summary>
public sealed record RunTemplateView(string Code, string ProjectType, bool IsActive, string Description, IReadOnlyList<string> Programs, IReadOnlyList<RunStepView> Steps,
    long? Id = null);

/// <summary>Klocek do dodania w edytorze szablonu: Unique – najwyżej jeden w szablonie (klocki systemowe); Basis – nazwa nowego etapu (numerowana).</summary>
public sealed record RunPaletteItem(string Key, string Label, string Hint, RunStepView Step, bool Unique);

/// <summary>Nazwy akcji etapów (RunActions) – ekran rozpoznaje rodzaj kafelka.</summary>
public sealed record RunActionNames(string Import, string Pin, string Checks, string Approval, string ApproveActuals, string ApproveEtc, string Reconcile, string ClosePeriod,
    string StartEtc);

public sealed record RunTemplatesView(
    IReadOnlyList<RunTemplateView> Templates,
    IReadOnlyList<RunRuleEditView> Rules,
    bool RulesAreStarters,
    bool MissingStarters,
    IReadOnlyList<RunProjectRow> Projects,
    IReadOnlyList<string> ProjectTypes,
    IReadOnlyList<string> Levels,
    IReadOnlyList<string> Gates,
    IReadOnlyList<string> Conditions,
    IReadOnlyList<RunRuleTable> RuleTables,
    IReadOnlyList<RunPaletteItem> Palette,
    IReadOnlyList<RunStepView> NewTemplateSteps,
    string NewRuleSql,
    RunActionNames Actions);

public sealed record RunStepInput(string? Name, string? Action, string? WarningGate, bool Approval, string? Description, string? Condition, bool Notify, IReadOnlyList<string>? Rules);

/// <summary>Szablon do zapisu: Id – identyfikator zapisanego szablonu (zmiana nazwy); null – nowy.</summary>
public sealed record RunTemplateInput(string? Code, string? ProjectType, bool IsActive, string? Description, IReadOnlyList<RunStepInput>? Steps, long? Id = null);

/// <summary>IsNew – nowy szablon (nazwa nie może być zajęta); zmiana – szablon wskazany identyfikatorem (Template.Id), nazwę można zmienić.</summary>
public sealed record RunTemplateSaveRequest(RunTemplateInput Template, bool IsNew);

public sealed record RunTemplateCodeRequest(string Code);

/// <summary>Wynik zapisu: Success – zapisano albo bez zmian; Issues – błędy i ostrzeżenia (struktura szablonu, słowniki).</summary>
public sealed record RunSaveResult(bool Success, IReadOnlyList<Issue> Issues, string Message);

public sealed record RunRuleInput(string? Name, string? Level, bool IsActive, string? Sql, string? ResultTemplate, string? Description);

/// <summary>Original – nazwa zapisanej reguły, którą reguła zastępuje (null – nowa reguła).</summary>
public sealed record RunRuleSaveRequest(string? Original, RunRuleInput Rule);

public sealed record RunRuleNameRequest(string Name);

public sealed record RunRuleCheck(string Error, IReadOnlyList<string> Tables);

public sealed record RunRuleTestRequest(RunRuleInput Rule, string Project);

/// <summary>Wynik testu reguły: kolumny i wiersze zapytania (wartości w formacie polskim), opis wyniku wiersza, opis uruchomienia; Error – błąd zapytania.</summary>
public sealed record RunRuleTestView(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlyList<string> Descriptions, string Note, string? Error);
