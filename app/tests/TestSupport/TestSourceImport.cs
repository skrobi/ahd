using Dapper;
using PzlEv.Modules.Import.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Dictionaries;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;

namespace PzlEv.Tests.TestSupport;

/// <summary>Kontrakt ISourceImport jak w module Import (SourceImport), bez okna logowania.</summary>
public sealed class TestSourceImport(ImportService service) : ISourceImport
{
    public IReadOnlyList<SourceDefinitionRow> Definitions() => service.Definitions();

    public Task<bool> SignIn() => Task.FromResult(true);

    public SourceImportResult Import(IReadOnlySet<string> sources, IProgress<string>? progress, CancellationToken cancellation, bool complete = false)
    {
        var run = service.Run(null, cancellation, sources, complete);
        return new SourceImportResult(run.BatchId, run.Count(FileDecisions.Imported), run.Count(FileDecisions.Error), run.NotStarted ?? run.Summary, run.Issues,
            run.Count(FileDecisions.Withdrawn));
    }

    public string? Busy() => service.RunningImport()?.Text;

    public IReadOnlyList<string> Locations() => service.Locations().Where(l => !l.IsManualFolder).Select(l => l.Name).ToList();

    /// <summary>
    /// Parametry programu wymagane przez etap Weryfikacja programu: źródło danych (słownik „Źródła danych”) i zestaw walutowy ACTUALS
    /// („Parametry projektu” → „Pole kwoty ACTUALS”) – wiersze bieżące wprost w tabelach słowników programu.
    /// </summary>
    public static void ProgramReady(SqlDatabase db, string project, string source = "ACTUALS_PAF", string amount = ProjectSettings.DefaultActualsAmount)
    {
        using var connection = db.Open();
        var sources = db.Table("dict.ProjectSource");
        var settings = db.Table("dict.ProjectSetting");
        connection.Execute(
            $"""
            INSERT INTO {sources} (RowId, Version, Project, SourceCode, RecordedAt, RecordedBy)
            SELECT ISNULL(MAX(RowId), 0) + 1, 1, @project, @source, SYSDATETIMEOFFSET(), N'test' FROM {sources};
            INSERT INTO {settings} (RowId, Version, Project, Name, Value, RecordedAt, RecordedBy)
            SELECT ISNULL(MAX(RowId), 0) + 1, 1, @project, @name, @amount, SYSDATETIMEOFFSET(), N'test' FROM {settings};
            """,
            new { project, source, name = ProjectSettings.ActualsAmount, amount });
    }
}
