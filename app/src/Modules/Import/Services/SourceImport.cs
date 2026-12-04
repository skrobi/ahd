using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Utils.Data;

namespace PzlEv.Modules.Import.Services;

/// <summary>Kontrakt ISourceImport dla innych modułów: logowanie do SharePoint (okno) i import wybranych źródeł.</summary>
public sealed class SourceImport(ImportService service, ISharePointLoginDialog dialog) : ISourceImport
{
    public IReadOnlyList<SourceDefinitionRow> Definitions() => service.Definitions();

    public Task<bool> SignIn() => SharePointSignIn.Run(service, dialog, _ => { });

    public string? Busy() => service.RunningImport()?.Text;

    public IReadOnlyList<string> Locations() => service.Locations().Where(l => !l.IsManualFolder).Select(l => l.Name).ToList();

    public SourceImportResult Import(IReadOnlySet<string> sources, IProgress<string>? progress, CancellationToken cancellation, bool complete = false)
    {
        var run = service.Run(progress is null ? null : new Progress(progress), cancellation, sources, complete);
        return new SourceImportResult(run.BatchId, run.Count(FileDecisions.Imported), run.Count(FileDecisions.Error), run.NotStarted ?? run.Summary, run.Issues,
            run.Count(FileDecisions.Withdrawn));
    }

    private sealed class Progress(IProgress<string> target) : IProgress<Models.ImportProgress>
    {
        public void Report(Models.ImportProgress value) => target.Report(value.Message);
    }
}
