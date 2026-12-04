using PzlEv.Shared.Models.Dictionaries;

namespace PzlEv.Modules.MasterData.Models;

// „Formuły narzutów CAS” na ekranie webowym Słowniki (CasFormulasApi): macierz grupy × kategorie (pule), formuła – klocki
// w zapisie słownika („base”, „p:<id>” – narzut puli, „r:<id>” – wskaźnik puli, + - * / ( )).

public sealed record CasPoolView(long Id, string Name, bool IsFccom);

/// <summary>Pole macierzy: pula naliczana w grupie (klocki formuły), formuła do czytania, problem (zapętlenie, błąd budowy).</summary>
public sealed record CasCellView(long Pool, IReadOnlyList<string> Tokens, string Readable, string? Problem);

public sealed record CasGroupView(long Id, string Name, string Description, IReadOnlyList<CasCellView> Cells);

public sealed record CasFormulasView(IReadOnlyList<CasPoolView> Pools, IReadOnlyList<CasGroupView> Groups, string Message);

/// <summary>Formuła puli w grupie: klocki albo null – pula nienaliczana.</summary>
public sealed record CasFormulaInput(long Pool, IReadOnlyList<string>? Tokens);

/// <summary>Sprawdzenie formuł grupy (wszystkie pola grupy po zmianie – zapętlenia).</summary>
public sealed record CasCheckRequest(IReadOnlyList<CasFormulaInput> Formulas);

public sealed record CasChangeInput(long Group, long Pool, IReadOnlyList<string>? Tokens);

public sealed record CasSaveRequest(IReadOnlyList<CasChangeInput> Changes);

public sealed record CasSaveResult(SaveStatus Status, string Message, CasFormulasView? Formulas);

// „Struktura P1S (PZLPROD)” na ekranie webowym Słowniki (P1sApi) – drzewo LOG.WBS tylko do odczytu.

/// <summary>Węzeł drzewa P1S: poziom kategorii, grupa albo element WBS (nieaktywny / usunięty – wyszarzony).</summary>
public sealed record P1sNodeView(string Title, bool Greyed, IReadOnlyList<P1sNodeView> Children);

/// <summary>available – jest połączenie z PZLPROD; message – stan („N elementów LOG.WBS”) albo powód braku drzewa.</summary>
public sealed record P1sTreeView(bool Available, string Message, IReadOnlyList<P1sNodeView> Tree);

public sealed record P1sGetRequest(bool Refresh = false);

public sealed record P1sSearchRequest(string Text);
