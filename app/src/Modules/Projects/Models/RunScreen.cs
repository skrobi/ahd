using PzlEv.Shared.Models.Dictionaries;

namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Parametry Projects.GetRun: program, uruchomienie (null – najnowsze) i uruchomienie do porównania (null – poprzednie zakończone;
/// 0 – bez porównania).
/// </summary>
public sealed record RunScreenRequest(string Code, long? PinId = null, long? ComparePinId = null);

/// <summary>Parametry akcji przebiegu (Projects.ContinueRun / ConfirmStep / RerunStep): program, uruchomienie, etap, komentarz.</summary>
public sealed record RunStepRequest(string Code, long PinId, int StepNo = 0, string? Comment = null);

/// <summary>Wynik akcji przebiegu: Started – przebieg ruszył w tle (koniec – zdarzenie Projects.RunFinished), inaczej powód.</summary>
public sealed record RunActionResult(bool Started, string Message);

/// <summary>Uruchomienie przebiegu na zakładce Przebieg (z RunPinRow); IsPeriodClose – wynik zamknięcia okresu (porównania „od zamknięcia do zamknięcia”).</summary>
public sealed record RunPinView(long PinId, string Code, int PinNo, string Status, DateTimeOffset StartedAt, string StartedBy, DateTimeOffset? FinishedAt,
    int Errors, int Warnings, string? Summary, string? Period, bool IsClosingWeek, bool IsFrozen, string FrozenText, bool IsLatest, bool IsPeriodClose = false);

/// <summary>Etap uruchomienia (z RunStepRow) z dostępnymi akcjami (tylko najnowsze, niezamrożone uruchomienie, gdy nic nie trwa).</summary>
public sealed record RunStepWebView(int No, string Name, string Action, string Status, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, string? ActedBy,
    int Errors, int Warnings, string? Comment, bool CanConfirm, bool CanRerun);

/// <summary>
/// Problem uruchomienia (wynik kontroli ERROR / WARNING): etap, kontrola, poziom (error / warning), element, opis, kwota; Change względem
/// uruchomienia porównywanego: "new" (nie było), "changed" (była inna kwota – Before), "same" (był taki sam), null – bez porównania.
/// </summary>
public sealed record RunProblemView(int? StepNo, string Check, string Level, string? Element, string Message, decimal? Amount, string? Change = null,
    decimal? Before = null);

/// <summary>Kontrola w porównaniu: liczba problemów teraz i w uruchomieniu porównywanym, nowe, rozwiązane, suma kwot teraz / było.</summary>
public sealed record RunCheckDiffView(string Check, string Level, int? StepNo, int Now, int Before, int New, int Resolved, decimal? AmountNow, decimal? AmountBefore);

/// <summary>
/// Porównanie uruchomienia z wcześniejszym (Base): kontrole było → jest, problemy rozwiązane (były, już ich nie ma; najwyżej
/// RunApi.MaxResolved), liczniki nowych / bez zmian / zmienionych / rozwiązanych.
/// </summary>
public sealed record RunComparisonView(RunPinView Base, IReadOnlyList<RunCheckDiffView> Checks, IReadOnlyList<RunProblemView> Resolved,
    int New, int Same, int Changed, int ResolvedCount);

/// <summary>
/// Zakładka Przebieg ekranu webowego programu: uruchomienia (od najnowszego), wybrane uruchomienie z etapami i problemami (najpierw błędy;
/// na kontrolę najwyżej RunApi.MaxPerCheck pozycji – ProblemTotal i Comparison.Checks liczą wszystkie), porównanie z wcześniejszym
/// uruchomieniem (CompareOptions – uruchomienia do wyboru, także zamknięcia wcześniejszych okresów), stan i postęp przebiegu w tle,
/// dostępne akcje. Available false – moduł Przebiegi nie jest uruchomiony.
/// </summary>
public sealed record RunScreenView(string Code, bool Available, bool Running, string? Progress, IReadOnlyList<RunPinView> Pins, RunPinView? Pin,
    IReadOnlyList<RunStepWebView> Steps, IReadOnlyList<RunProblemView> Problems, bool CanStart, bool CanContinue, int ProblemTotal = 0,
    IReadOnlyList<RunPinView>? CompareOptions = null, RunComparisonView? Comparison = null, IReadOnlyList<LookupOption>? CurrencySets = null);

/// <summary>Zdarzenie Projects.RunProgress: postęp przebiegu w tle.</summary>
public sealed record RunProgressEvent(string Code, string Text);
