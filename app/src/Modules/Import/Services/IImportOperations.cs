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
}
