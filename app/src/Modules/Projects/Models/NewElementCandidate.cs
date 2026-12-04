namespace PzlEv.Modules.Projects.Models;

/// <summary>
/// Element CES (PSP) z kosztami w ACTUALS, którego nie ma w nakładce, a którego kod leży pod elementem nakładki (kod
/// węzła + kropka; najdłuższy pasujący) – propozycja dołożenia w trybie edycji struktury (docs/performance-objectives.md,
/// rozdz. 4.2a). ParentKey / ParentName – węzeł, pod który trafia; Acwp, Hours – z ACTUALS struktury;
/// Name – nazwa elementu z ACTUALS (CO object name; brak – null, nazwa węzła = kod elementu).
/// </summary>
public sealed record NewElementCandidate(string WbsElement, long ParentKey, string ParentName, decimal Acwp, decimal Hours, string? Name = null);
