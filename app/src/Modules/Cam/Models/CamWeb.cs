using PzlEv.Modules.Cam.Services;
using PzlEv.Shared.Utils.Data;

namespace PzlEv.Modules.Cam.Models;

// Ekran webowy CAM (Services/CamApi, metody Cam.*) – to, co dotąd ekran WPF (CamView): estymacje WP (lista zadań cyklu i formularz),
// postęp estymacji, wyniki EV. Teksty i wyliczenia – CamScreen.

public sealed record CamPersonView(string Code, string Label);

/// <summary>Start ekranu: Available – moduł Projekty (dane WP) dostępny; Message – brak modułu albo CAM-ów.</summary>
public sealed record CamStart(bool Available, string Message, IReadOnlyList<CamPersonView> Cams, string CycleText);

public sealed record CamRequest(string Cam);

/// <summary>Wczytanie WP CAM-a: Refresh – koszty i produkcja programów od nowa („Odśwież”); inaczej – z wcześniejszego odczytu programu.</summary>
public sealed record CamLoadRequest(string Cam, bool Refresh = false);

/// <summary>Doczytanie kosztów i produkcji jednego programu z listy Pending (Cam.LoadProgram); Refresh – od nowa.</summary>
public sealed record CamProgramRequest(string Cam, string Project, bool Refresh = false);

/// <summary>
/// Lista zadań cyklu CAM-a: Status – brak WP, dane niepełne; CanUseProgramCurrency – programy CAM-a w jednej walucie (wyniki EV);
/// Pending – programy bez kosztów i produkcji (doczytywane w tle – Cam.LoadProgram; ich WP bez propozycji z produkcji).
/// </summary>
public sealed record CamWorklist(string Cam, string CycleText, string ProgressText, string Status, IReadOnlyList<CamWorkRow> Rows, bool CanUseProgramCurrency,
    IReadOnlyList<string> Pending);

/// <summary>Currency null – domyślna (waluta programu, gdy wspólna, inaczej PLN).</summary>
public sealed record CamResultsRequest(string Cam, CamScope Scope, CamCurrency? Currency);

public sealed record CamResultsView(CamScope Scope, CamCurrency Currency, bool CanUseProgramCurrency, CamResultsData Data);

public sealed record CamWpRequest(string Cam, string Project, string Wp);

/// <summary>Wiersz roku formularza: propozycja systemu (null – bez propozycji), wartość CAM.</summary>
public sealed record CamLineView(int Year, decimal? Proposal, decimal Value);

/// <summary>
/// Wartości formularza: InvalidValues – w tabeli jest wartość, której nie da się odczytać (zapis odmówiony, jak na ekranie WPF); Others – inne
/// koszty w latach; Overheads – narzut materiałowy w latach.
/// </summary>
public sealed record CamDraft(DateOnly? ForecastStart, DateOnly? ForecastFinish, DateOnly? ActualStart, DateOnly? ActualFinish, string? Justification,
    IReadOnlyList<CamLineView>? Hours, IReadOnlyList<CamLineView>? Materials, bool InvalidValues, IReadOnlyList<CamLineView>? Others = null,
    IReadOnlyList<CamLineView>? Overheads = null);

public sealed record CamDraftRequest(string Cam, string Project, string Wp, CamDraft Draft);

public sealed record CamSaveRequest(string Cam, string Project, string Wp, CamDraft Draft, bool Submit);

/// <summary>
/// Formularz estymacji WP: nagłówek, status i blokada, uwaga analityka (zwrócona), kontekst, wartości, źródła propozycji, historia, wyliczenia;
/// część CAM-a (estymacja dzielona): Part – opis jego rodzajów kosztu (null – cały WP), Kinds – rodzaje do edycji („hours”, „materials”,
/// „overheads”, „others”), Main – CAM główny (daty WP); Overheads – narzut materiałowy w latach, OverheadSource – źródło propozycji.
/// </summary>
public sealed record CamEditor(
    string Project,
    string Wp,
    string Title,
    string Subtitle,
    string Status,
    bool Editable,
    string? ReviewNote,
    IReadOnlyList<SummaryTile> Context,
    DateOnly? ForecastStart,
    DateOnly? ForecastFinish,
    DateOnly? ActualStart,
    DateOnly? ActualFinish,
    string Justification,
    IReadOnlyList<CamLineView> Hours,
    IReadOnlyList<CamLineView> Materials,
    string HoursSource,
    string MaterialSource,
    string ActualNote,
    IReadOnlyList<string> History,
    CamEditorCalc Calc,
    IReadOnlyList<CamLineView>? Others = null,
    string OtherSource = "",
    string? Part = null,
    IReadOnlyList<string>? Kinds = null,
    bool Main = true,
    IReadOnlyList<CamLineView>? Overheads = null,
    string OverheadSource = "");

/// <summary>Wynik zapisu szkicu albo wysyłki: Editor – formularz po zapisie (null – bez zmian).</summary>
public sealed record CamSaveResult(bool Ok, string Message, CamEditor? Editor);

public sealed record CamProgressRequest(bool Refresh);

/// <summary>
/// Zadania WP w formularzu estymacji (Cam.Tasks): zadania ze struktury programu (docs/performance-objectives.md, rozdz. 4.2b) i BAC godzin WP
/// (podpowiedź „pozostało wg zadań”).
/// </summary>
public sealed record CamTasksView(IReadOnlyList<CamTask> Tasks, decimal BacHours);

/// <summary>Postęp zadań od CAM-a (Cam.SaveTasks) – tylko zmienione zadania.</summary>
public sealed record CamTasksSaveRequest(string Cam, string Project, string Wp, IReadOnlyList<CamTaskProgress>? Tasks);

/// <summary>Wynik zapisu postępu zadań: View – zadania po zapisie (null – bez zmian).</summary>
public sealed record CamTasksSaveResult(bool Ok, string Message, CamTasksView? View);
