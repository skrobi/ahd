namespace PzlEv.Modules.Projects.Models;

// Kreator programu na ekranie webowym (Projects/Services/WizardApi, trasa /projects/new).

public sealed record WizardOption(string Value, string Label, string? Description = null);

/// <summary>
/// Start kreatora: typy programu, zestawy walutowe ACTUALS, szablony przebiegów (DefaultRun – szablon domyślny typu), słowniki programu,
/// opis mapowania P1S, Problem – nie udało się wczytać danych z bazy (kreator działa, kontrole mogą być niepełne).
/// </summary>
public sealed record WizardStart(
    IReadOnlyList<WizardOption> Types,
    IReadOnlyList<WizardOption> CurrencySets,
    IReadOnlyList<WizardOption> RunTemplates,
    IReadOnlyDictionary<string, string?> DefaultRun,
    string MappingInfo,
    string? Problem);

public sealed record WizardBasicsRequest(string? Code, string? Name, string? Type);

/// <summary>Kontrola danych podstawowych: kod w zapisie kanonicznym, problemy (ERROR blokuje „Dalej”), podgląd folderów.</summary>
public sealed record WizardBasicsView(string Code, IReadOnlyList<ObjectivesIssue> Issues, string FolderPreview);

/// <summary>Kreator: kod programu (może być pusty) i nakładka z ekranu.</summary>
public sealed record WizardTreeRequest(string? Code, IReadOnlyList<PoNode>? Nodes);

/// <summary>Wczytanie słownika z pliku: słownik (kod) i stan kreatora.</summary>
public sealed record WizardDictionaryRequest(string Dictionary, string? Code, IReadOnlyList<PoNode>? Nodes);

/// <summary>Słownik globalny – stan (krok 3).</summary>
public sealed record WizardGlobalView(string Name, int Rows, string LastChange);

/// <summary>
/// Słownik programu w kroku 3: wczytywany z pliku (Stored), plik i arkusz, podsumowanie podglądu, liczba błędów, problemy (do 30), zmiany
/// („+ klucz”, „~ zmiana”, „− klucz” – do 15 każdego rodzaju).
/// </summary>
public sealed record WizardDictionaryView(string Code, string Name, bool Stored, string File, string Summary, int Rows, int Errors,
    IReadOnlyList<ObjectivesIssue> Issues, IReadOnlyList<string> Lines);

public sealed record WizardDictionariesView(IReadOnlyList<WizardGlobalView> Globals, IReadOnlyList<WizardDictionaryView> Dictionaries, string? Message);

public sealed record WizardFoldersView(string Preview, string ItRequest, IReadOnlyList<ObjectivesIssue> Checks);

public sealed record WizardSummaryRequest(string? Code, string? Name, string? Type, string? CurrencySet, IReadOnlyList<PoNode>? Nodes);

public sealed record WizardAnalyticRow(int Depth, string Name, bool IsVirtual, string? WbsElement, string P1s, string Wps, string Cams, decimal BacHours,
    decimal BacMaterial, string? Start, string? Finish, string? Gap);

public sealed record WizardCamRow(string Cam, int Wps, decimal BacHours, decimal BacMaterial, string? Start, string? Finish);

/// <summary>Podsumowanie (krok 5): opis programu, kontrole, baza analityczna (nakładka ↔ WP ↔ CAM ↔ budżet ↔ harmonogram), wg CAM, sumy, waluta.</summary>
public sealed record WizardSummaryView(string Text, IReadOnlyList<ObjectivesIssue> Checks, IReadOnlyList<WizardAnalyticRow> Rows, IReadOnlyList<WizardCamRow> ByCam,
    string Totals, string Currency);

public sealed record WizardCreateRequest(string? Code, string? Name, string? Type, string? CurrencySet, string? RunTemplate, IReadOnlyList<PoNode>? Nodes);

/// <summary>Utworzenie programu: utworzony, wykonane kroki, problemy (ERROR – program nie utworzony), komunikat.</summary>
public sealed record WizardCreateResult(bool Created, string Code, IReadOnlyList<string> Steps, IReadOnlyList<ObjectivesIssue> Issues, string Message);
