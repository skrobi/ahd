namespace PzlEv.Modules.Projects.Models;

/// <summary>Estymacje CAM WP wiersza struktury (dwuklik w kolumnie „Estymacja CAM”).</summary>
public sealed record StructureCamRequest(string Code, string RowId);

/// <summary>Wartość roku estymacji: rodzaj kosztu, rok, wartość.</summary>
public sealed record StructureCamLine(string Label, int Year, decimal Value);

/// <summary>Zdarzenie historii estymacji: kiedy, kto (konto Windows), status, co się zmieniło, komentarz.</summary>
public sealed record StructureCamEvent(string When, string By, string Status, string Summary, string Comment);

/// <summary>Estymacja części WP jednego CAM-a: CAM, rodzaje kosztu, status, wartości lat, prognozowany koniec, wysłał i ocenił (kto, kiedy), uwaga, historia.</summary>
public sealed record StructureCamPart(string Cam, string? Part, string Status, string? Currency, IReadOnlyList<StructureCamLine> Lines, string Finish,
    string Submitted, string Reviewed, string Note, IReadOnlyList<StructureCamEvent> History);

/// <summary>Estymacje WP w cyklu: WP, nazwa, cykl, stan (jak kolumna „Estymacja CAM”), wprowadzone części („1/3”), części z zapisaną estymacją.</summary>
public sealed record StructureCamView(string Wp, string Name, string Cycle, string State, string? Entered, IReadOnlyList<StructureCamPart> Parts);
