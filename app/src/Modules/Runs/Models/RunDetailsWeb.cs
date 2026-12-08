namespace PzlEv.Modules.Runs.Models;

// Szczegóły przebiegu programu na zakładce Przebieg ekranu webowego (Runs/Services/RunDetailsApi, metody Runs.*) – to, co dotąd
// pokazywał panel przebiegu WPF (RunPanelView): macierz kontroli, wyniki reguł wiersz po wierszu, linie ACTUALS, dziennik, estymacje CAM.

/// <summary>Program i uruchomienie (null – najnowsze).</summary>
public sealed record RunDetailsRequest(string Project, long? PinId = null);

/// <summary>Etap uruchomienia: bramka (zatwierdzenie ręczne, próg WARNING) i opis z definicji zapisanej w uruchomieniu.</summary>
public sealed record RunStepInfo(int No, string Gate, string? Description);

public sealed record RunLogEntry(DateTimeOffset At, string User, string Message);

/// <summary>Komórka macierzy: poziom (error, warning, info, ok; null – brak wyników) i tekst („3 ERROR”, „OK”, „–”).</summary>
public sealed record RunMatrixCellView(long PinId, string? Level, string Text);

public sealed record RunMatrixRowView(string Check, IReadOnlyList<RunMatrixCellView> Cells);

public sealed record RunMatrixColumnView(long PinId, string Label, string Detail);

/// <summary>
/// Szczegóły uruchomienia: przebieg programu (szablon), definicja i stan uruchomienia, zakres (okresy, uruchomienie porównywane), zmiany po
/// przypięciu (null – bez zmian), etapy (bramka, opis), dziennik, macierz kontroli ostatnich uruchomień, „Otwórz zamknięcie” (CanReopen).
/// </summary>
public sealed record RunDetailsView(long? PinId, string Assigned, string Definition, string Scope, string? PinChanges, IReadOnlyList<RunStepInfo> Steps,
    IReadOnlyList<RunLogEntry> Log, IReadOnlyList<RunMatrixColumnView> MatrixColumns, IReadOnlyList<RunMatrixRowView> Matrix, bool CanReopen, string FrozenText);

/// <summary>„Pokaż zmiany” – zakres ekranu „Zmiany ACWP” (AcwpChangesRequest bez programu).</summary>
public sealed record RunChangesLink(string? Kind, IReadOnlyCollection<string>? WbsElements, string? CostElement, long? PinId, string Scope);

/// <summary>„Popraw w aplikacji” – słownik (nazwa albo kod z kolumny Slownik) i filtr tabeli.</summary>
public sealed record RunFixLink(string Dictionary, string? Filter);

/// <summary>Wynik kontroli (komórka macierzy): poziom ERROR / WARNING / INFO / OK, element, opis, kwota, akcje.</summary>
public sealed record RunIssueItem(long Id, string Level, string Check, string? Element, string Message, decimal? Amount, RunChangesLink? Changes, RunFixLink? Fix);

public sealed record RunCellRequest(string Project, long PinId, string Check);

public sealed record RunCellView(string Title, IReadOnlyList<RunIssueItem> Issues);

/// <summary>Wyniki etapu (StepNo null – uruchomienie bez etapów: wszystkie wyniki).</summary>
public sealed record RunStepResultsRequest(string Project, long PinId, int? StepNo);

/// <summary>Reguła (kontrola) w wynikach etapu: poziom najgorszego wyniku, liczba problemów.</summary>
public sealed record RunRuleSummary(string Name, string Level, string LevelText, int Problems);

public sealed record RunRuleRequest(string Project, long PinId, int? StepNo, string Rule);

/// <summary>Wiersz wyniku reguły: numer, poziom, problem, wskazówka, wartości kolumn zapytania, akcje.</summary>
public sealed record RunResultRowView(int Index, string Level, string Problem, string? Hint, IReadOnlyList<string> Values, RunChangesLink? Changes, RunFixLink? Fix);

/// <summary>
/// Wynik reguły: co sprawdza (Context), dane zapytania (Data), zakres uruchomienia (Scope), kolumny zapytania (Numeric – liczbowe),
/// wiersze, wskazówka wspólna dla wszystkich wierszy.
/// </summary>
public sealed record RunRuleView(string Name, string Context, string Data, string Scope, IReadOnlyList<string> Columns, IReadOnlyList<string> Numeric,
    IReadOnlyList<RunResultRowView> Rows, string? CommonHint);

public sealed record RunLinesRequest(string Project, long PinId, int? StepNo, string Rule, int Row);

public sealed record RunLineView(string? WbsElement, string? CostElement, string Period, string? CreatedOn, string? CostElementName, string? Name, string? Partner,
    string? PurchaseOrder, string? Invoice, string? Order, decimal? Quantity, decimal? Amount, string FileName, int RowNumber);

/// <summary>Linie ACTUALS wiersza wyniku (zakres z kolumn wiersza, stan plików z chwili przypięcia); Title – zakres, liczba, suma albo powód braku.</summary>
public sealed record RunLinesView(string Title, IReadOnlyList<RunLineView> Lines);

/// <summary>Wynik reguły (i linie ACTUALS wiersza Row, gdy podany) do Excela.</summary>
public sealed record RunExportRequest(string Project, long PinId, int? StepNo, string Rule, int? Row);

public sealed record RunExportResult(bool Done, string Message, string? Path = null);

public sealed record RunReopenRequest(string Project, long PinId, string? Comment);

public sealed record RunReopenResult(bool Started, string Message);

/// <summary>Etap „Zatwierdzenie ETC” uruchomienia.</summary>
public sealed record RunCamRequest(string Project, long PinId, int StepNo);

/// <summary>Estymacja WP: status, wymagana, ETC godzin, materiał (waluta), koniec, kto i kiedy wysłał / ocenił, uwaga; Version – do decyzji.</summary>
/// <summary>Estymacja części WP CAM-a w panelu etapu: Part – rodzaje kosztu przy estymacji dzielonej (null – cały WP), Other – ETC innych kosztów, MaterialOverhead – ETC narzutu materiałowego.</summary>
public sealed record RunCamItem(string Wp, string Name, string Cam, bool Required, string Status, string Tone, decimal? EtcHours, decimal? Material, string? Currency,
    string? Finish, string Submitted, string Reviewed, string Note, DateTimeOffset? Version, string? Part = null, decimal? Other = null,
    decimal? MaterialOverhead = null);

public sealed record RunCamNotification(string When, string Cam, string Email, string Result, string Tone, string Wps, string Message);

/// <summary>Powiadomienia CAM w cyklu (etap z powiadomieniem); CanResend – ostatnie uruchomienie.</summary>
public sealed record RunCamNotifyView(string Title, bool CanResend, IReadOnlyList<RunCamNotification> Rows, string Message);

/// <summary>
/// Estymacje CAM programu w cyklu przebiegu: podsumowanie, liczniki wymaganych WP, decyzje (Editable – ostatnie uruchomienie, etap czeka),
/// komunikat (termin minął, wynik decyzji), pozycje, powiadomienia (null – etap bez powiadomienia).
/// </summary>
public sealed record RunCamView(string Cycle, string Summary, bool Editable, int Required, int Approved, int Sent, int AtCam, int Missing, string Message,
    IReadOnlyList<RunCamItem> Items, RunCamNotifyView? Notify);

/// <summary>
/// Decyzja o estymacji części WP: approve, return (uwaga), reopen (komentarz), correct („Popraw i zatwierdź” – Lines, komentarz w Note);
/// Version – wersja widziana na ekranie; Cam – CAM części (estymacja dzielona; null – jedyna część WP).
/// </summary>
public sealed record RunCamDecisionRequest(string Project, long PinId, int StepNo, string Wp, string Decision, string? Note, DateTimeOffset? Version, string? Cam = null,
    IReadOnlyList<RunCamLineEdit>? Lines = null);

/// <summary>Wiersz lat estymacji: rodzaj kosztu (H – godziny, M – materiały, V – narzut materiałowy, O – inne koszty), opis, rok, propozycja systemu, wartość.</summary>
public sealed record RunCamLine(string Kind, string Label, int Year, decimal? Proposal, decimal Value);

/// <summary>Zdarzenie historii estymacji: kiedy, kto (konto Windows), status po zdarzeniu, co się zmieniło, komentarz.</summary>
public sealed record RunCamEvent(string When, string By, string Status, string Summary, string Comment);

/// <summary>Estymacja części WP CAM-a (wiersz panelu etapu).</summary>
public sealed record RunCamDetailRequest(string Project, long PinId, int StepNo, string Wp, string? Cam = null);

/// <summary>
/// Szczegóły estymacji części WP w panelu etapu: wiersze lat, prognoza, uzasadnienie CAM-a, historia (kto i kiedy zapisywał, wysyłał,
/// oceniał i poprawiał – od najnowszego); CanCorrect – „Popraw i zatwierdź” (decyzje możliwe, estymacja wysłana albo zatwierdzona); Version – do decyzji.
/// </summary>
public sealed record RunCamDetailView(string Wp, string Name, string Cam, string? Part, string Status, string? Currency, IReadOnlyList<RunCamLine> Lines,
    string Forecast, string Justification, IReadOnlyList<RunCamEvent> History, bool CanCorrect, DateTimeOffset? Version);

/// <summary>Poprawiona wartość roku (decyzja „correct”): rodzaj kosztu (H, M, V, O), rok, wartość.</summary>
public sealed record RunCamLineEdit(string Kind, int Year, decimal Value);

/// <summary>Nowa runda estymacji programu w cyklu etapu z komentarzem dla CAM-ów.</summary>
public sealed record RunCamRoundRequest(string Project, long PinId, int StepNo, string? Comment);
