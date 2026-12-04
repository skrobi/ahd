using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Modules.Import.Services;

/// <summary>
/// Metody mostka ekranu webowego Import RABIT (docs/architektura.md, rozdz. 5.4) – przebieg:
/// „Importuj” = czy nikt inny nie importuje → logowanie do SharePoint → sprawdzenie źródeł → import
/// (ImportService.Run) z postępem plików; „Pobierz” przy pliku sprawdzenia (Import.RunFile) – ten sam przebieg dla jednego
/// pliku, wymuszony także gdy plik jest bez zmian (ImportService.RunFile); „Sprawdź źródła” – bez importu; „Anuluj” – przerwanie importu;
/// ostatnie dane w bazie (Import.GetLatestFiles) i „Usuń” wersji pliku z danymi (Import.DeleteFile, ImportService.DeleteFile).
/// Import działa w tle: wynik od razu (Import.Run), dalej zdarzenia Import.Progress, Import.Checked, Import.Completed,
/// Import.Error. Jedna operacja ekranu naraz (Busy). signIn – logowanie do SharePoint (okno WinForms, moduł).
/// Pliki, których nazwa nie pasuje do maski żadnej definicji źródła (nierozpoznane), ekran nie pokazuje: nie ma ich
/// w sprawdzeniu, postępie, wyniku ani szczegółach importu (razem z ich problemami); w bazie są zapisane jak dotąd.
/// </summary>
public sealed class ImportApi(IImportOperations operations, IImportStore store, IProblemLog problems, IClock clock, Func<Action<string>, Task<bool>> signIn)
{
    public const int MaxHistory = 500;
    public const string Checking = "sprawdzanie źródeł";
    public const string Importing = "import";

    private static readonly ILogger Logger = Log.ForContext("Module", ModuleKeys.Import);

    private readonly Lock _gate = new();
    private readonly Dictionary<(string, string), string> _fileStatuses = [];
    private string? _busy;
    private CancellationTokenSource? _cancellation;
    private ImportCheckView? _lastCheck;
    private long? _batchId;
    private DateTimeOffset _startedAt;
    private string _message = "";

    /// <summary>Zakończenie ostatniego importu w tle (testy).</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    public void Register(BridgeRouter router)
    {
        router.Register("Import.GetState", _ => Task.FromResult(State()));
        router.Register<HistoryRequest, IReadOnlyList<ImportBatchRow>>("Import.GetHistory", (request, _) =>
            Task.FromResult(store.Batches(Math.Clamp(request.Count, 1, MaxHistory))));
        router.Register<BatchRequest, ImportBatchDetails>("Import.GetBatchDetails", (request, _) => Task.FromResult(Details(request.BatchId)));
        router.Register("Import.CheckSources", ct => CheckSources(router, ct));
        router.Register("Import.Run", _ => Task.FromResult(Start(router, null)));
        router.Register<ImportFileRequest, ImportStarted>("Import.RunFile", (request, _) =>
        {
            if (string.IsNullOrWhiteSpace(request.Location) || string.IsNullOrWhiteSpace(request.FileName))
                throw new BridgeException(BridgeErrorCodes.InvalidParams, "Brak lokalizacji albo nazwy pliku");
            return Task.FromResult(Start(router, request));
        });
        router.Register("Import.Cancel", _ => Task.FromResult(Cancel()));
        router.Register<HistoryRequest, IReadOnlyList<SourceFileRow>>("Import.GetLatestFiles", (request, _) =>
            Task.FromResult(store.LatestFiles(Math.Clamp(request.Count, 1, MaxHistory))));
        router.Register<StoredFileRequest, StoredFileDeleted>("Import.DeleteFile", (request, _) => Task.FromResult(DeleteFile(request.FileId)));
    }

    /// <summary>„Usuń” przy ostatnich danych – nie w trakcie operacji ekranu (import, sprawdzanie); blokada importu w ImportService.</summary>
    public StoredFileDeleted DeleteFile(long fileId)
    {
        if (fileId <= 0)
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Niepoprawny numer wersji pliku");
        lock (_gate)
            if (_busy is not null)
                return new StoredFileDeleted(false, $"Nie usunięto – trwa {_busy}.");
        var refused = operations.DeleteFile(fileId);
        return new StoredFileDeleted(refused is null, refused ?? "Usunięto dane pliku – wróci przy kolejnym imporcie.");
    }

    public ImportState State()
    {
        var holder = operations.RunningImport();
        lock (_gate)
        {
            var run = _busy == Importing
                ? new ImportRunSnapshot(_batchId, _startedAt, _message, _fileStatuses.Select(f => new ImportFileStatus(f.Key.Item1, f.Key.Item2, f.Value)).ToList())
                : null;
            return new ImportState(operations.Locations(), _busy == Importing || holder is null ? null : holder.Text, _busy, run, _lastCheck,
                store.Batches(1).FirstOrDefault());
        }
    }

    public ImportBatchDetails Details(long batchId)
    {
        if (batchId <= 0)
            throw new BridgeException(BridgeErrorCodes.InvalidParams, "Niepoprawny numer importu");
        var batch = store.Batches(MaxHistory).FirstOrDefault(b => b.Id == batchId);
        var reference = ImportBatchRow.ProblemReference(batchId);
        var open = problems.Open().Where(p => p.Reference == reference && p.Check != ImportService.UnrecognizedCheck)
            .OrderBy(p => p.Level == CheckLevel.Error ? 0 : 1)
            .Select(p => new ImportIssueView(Level(p.Level), p.Message, p.Element)).ToList();
        return new ImportBatchDetails(batch, store.Seen(batchId).Where(f => f.Decision != FileDecisions.Unrecognized).ToList(), open);
    }

    private async Task<ImportCheckView> CheckSources(BridgeRouter router, CancellationToken cancellation)
    {
        Begin(Checking);
        try
        {
            if (!await signIn(message => Progress(router, message)))
                throw new BridgeException("SignInCancelled", "Sprawdzenie źródeł przerwane – logowanie do SharePoint anulowane.");
            cancellation.ThrowIfCancellationRequested();
            var check = Map(await Task.Run(operations.Check, cancellation));
            lock (_gate)
                _lastCheck = check;
            return check;
        }
        finally
        {
            End();
        }
    }

    /// <param name="file">Wymuszony import jednego pliku (Import.RunFile); null – pełny import.</param>
    private ImportStarted Start(BridgeRouter router, ImportFileRequest? file)
    {
        if (operations.RunningImport() is { } holder)
            throw new BridgeException("Busy", $"Import nie rozpoczęty – trwa import: {holder.Text}.");
        Begin(Importing);
        var cancellation = new CancellationTokenSource();
        lock (_gate)
        {
            _cancellation = cancellation;
            _fileStatuses.Clear();
            _batchId = null;
            _startedAt = clock.Now;
            _message = "Logowanie do SharePoint…";
        }
        Completion = Task.Run(() => RunImport(router, cancellation, file));
        return new ImportStarted(_startedAt);
    }

    private async Task RunImport(BridgeRouter router, CancellationTokenSource cancellation, ImportFileRequest? file)
    {
        try
        {
            Progress(router, "Logowanie do SharePoint…");
            if (!await signIn(message => Progress(router, message)))
            {
                router.Publish("Import.Error", new ImportErrorEvent("Import nie rozpoczęty – logowanie do SharePoint anulowane."));
                return;
            }
            Progress(router, "Sprawdzanie źródeł…");
            var check = Map(operations.Check());
            lock (_gate)
                _lastCheck = check;
            router.Publish("Import.Checked", check);
            var progress = new SyncProgress(p => OnProgress(router, p));
            var result = file is null
                ? operations.Run(progress, cancellation.Token)
                : operations.RunFile(file.Location, file.FileName, progress, cancellation.Token);
            var unrecognized = result.Count(FileDecisions.Unrecognized);
            router.Publish("Import.Completed", new ImportCompletedEvent(
                result.BatchId, result.Cancelled, result.NotStarted, result.Summary, result.Files.Count - unrecognized,
                result.Count(FileDecisions.Imported), result.Count(FileDecisions.Skipped), result.Count(FileDecisions.Duplicate),
                unrecognized, result.Count(FileDecisions.Error),
                result.Issues.Where(i => !i.Message.StartsWith(ImportService.UnrecognizedPrefix, StringComparison.Ordinal))
                    .Select(i => new ImportIssueView(Level(i.Level), i.Message, i.Element)).ToList()));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Import przerwany błędem");
            router.Publish("Import.Error", new ImportErrorEvent($"Import przerwany błędem: {ex.Message}"));
        }
        finally
        {
            lock (_gate)
                _cancellation = null;
            cancellation.Dispose();
            End();
        }
    }

    private bool Cancel()
    {
        lock (_gate)
        {
            if (_cancellation is null)
                return false;
            Logger.Information("Import anulowany na ekranie");
            _cancellation.Cancel();
            return true;
        }
    }

    private void OnProgress(BridgeRouter router, ImportProgress progress)
    {
        // Plik spoza maski definicji – ekran go nie pokazuje.
        if (progress.Status?.StartsWith(FileDecisions.Unrecognized, StringComparison.Ordinal) == true)
            return;
        lock (_gate)
        {
            _message = progress.Message;
            if (progress.BatchId is { } batch)
                _batchId = batch;
            if (progress.FileName is not null && progress.Status is not null)
                _fileStatuses[(progress.Location ?? "", progress.FileName)] = progress.Status;
        }
        router.Publish("Import.Progress", new ImportProgressEvent(progress.Message, progress.BatchId, progress.Location, progress.FileName, progress.Status, clock.Now));
    }

    private void Progress(BridgeRouter router, string message)
    {
        if (message.Length == 0)
            return;
        lock (_gate)
            _message = message;
        router.Publish("Import.Progress", new ImportProgressEvent(message, null, null, null, null, clock.Now));
    }

    private void Begin(string operation)
    {
        lock (_gate)
        {
            if (_busy is not null)
                throw new BridgeException("Busy", $"Trwa {_busy} – poczekaj na zakończenie.");
            _busy = operation;
        }
    }

    private void End()
    {
        lock (_gate)
            _busy = null;
    }

    private ImportCheckView Map(SourcesCheckResult check) =>
        new(check.Locations, check.Files.Where(f => f.Matches).Select(ImportFileView.From).ToList(), clock.Now);

    private static string Level(CheckLevel level) => level == CheckLevel.Error ? "error" : level == CheckLevel.Warning ? "warning" : "ok";

    /// <summary>Postęp bez przełączania wątku (Progress&lt;T&gt; wymaga kontekstu okna) – zdarzenia idą od razu do ekranu.</summary>
    private sealed class SyncProgress(Action<ImportProgress> report) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => report(value);
    }
}
