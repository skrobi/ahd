using PzlEv.Shared.Models.Db;

namespace PzlEv.Modules.Import.Models;

/// <summary>
/// Stan ekranu Import (Import.GetState): lokalizacje, import innej osoby (RunningElsewhere – kto i od kiedy; null – nikt),
/// operacja tego ekranu (Busy: sprawdzanie albo import), trwający import, ostatnie sprawdzenie źródeł i ostatni import
/// z historii (LastBatch – kiedy był ostatni import; null – brak importów).
/// </summary>
public sealed record ImportState(
    IReadOnlyList<ImportLocation> Locations,
    string? RunningElsewhere,
    string? Busy,
    ImportRunSnapshot? Run,
    ImportCheckView? LastCheck,
    ImportBatchRow? LastBatch);
