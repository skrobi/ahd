namespace PzlEv.Modules.Import.Models;

/// <summary>
/// Stan ekranu Import (Import.GetState): lokalizacje, import innej osoby (RunningElsewhere – kto i od kiedy; null – nikt),
/// operacja tego ekranu (Busy: sprawdzanie albo import), trwający import i ostatnie sprawdzenie źródeł.
/// </summary>
public sealed record ImportState(
    IReadOnlyList<ImportLocation> Locations,
    string? RunningElsewhere,
    string? Busy,
    ImportRunSnapshot? Run,
    ImportCheckView? LastCheck);
