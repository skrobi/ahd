using PzlEv.Modules.Import.Models;
using PzlEv.Shared.Utils.Data;

namespace PzlEv.Modules.Import.Services;

/// <summary>Operacje importu używane przez ekran (ImportService) – kontrakt, żeby przebieg ekranu webowego dało się testować bez sieci.</summary>
public interface IImportOperations
{
    IReadOnlyList<ImportLocation> Locations();

    LockHolder? RunningImport();

    SourcesCheckResult Check();

    ImportRunResult Run(IProgress<ImportProgress>? progress = null, CancellationToken cancellation = default, IReadOnlySet<string>? sources = null);

    /// <summary>Wymuszony import jednego pliku lokalizacji (także bez zmian od ostatniego importu).</summary>
    ImportRunResult RunFile(string location, string fileName, IProgress<ImportProgress>? progress = null, CancellationToken cancellation = default);

    /// <summary>Usunięcie zapisanej wersji pliku z danymi (ekran Import RABIT, „Usuń”) – komunikat wyniku; null – usunięto.</summary>
    string? DeleteFile(long fileId);
}
