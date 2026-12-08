using System.Globalization;
using System.IO;
using System.Net.Http;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Sources;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Files;
using Serilog;

namespace PzlEv.Modules.Import.Services;

/// <summary>
/// Import źródeł G1 (docs/pipeline-fazy.md): wszystkie aktywne lokalizacje RABIT i folder Do_importu. Dla każdego
/// pliku decyzja: nierozpoznany (brak prefiksu – WARNING), pominięty (te same metadane), duplikat (ten sam
/// SHA-256), zaimportowany (wersja pliku + dane kanoniczne) albo błąd. Błąd pliku lub niedostępna lokalizacja
/// nie zatrzymuje pozostałych. Kontrola przepływu: wiersze i sumy kwot kanonicznych = kolumny pliku (także w bazie po zapisie).
/// </summary>
public sealed class ImportService(IImportStore store, AppServices services, Func<FileDownloader>? downloader = null, Func<SharePointListing>? listing = null) : IImportOperations
{
    public const string StageDownload = "1/4 pobieranie na dysk";
    public const string StageCheck = "2/4 sprawdzanie pliku (duplikat, nagłówek, parser)";
    public const string StageRows = "3/4 odczyt i zapis wierszy do bazy";
    public const string StageCount = "3/4 liczenie wierszy";
    public const string StageFinish = "4/4";

    /// <summary>Próby zapisu pliku, gdy SQL Server wycofa transakcję po zakleszczeniu z inną sesją (błąd 1205).</summary>
    public const int DeadlockAttempts = 3;

    public const string Area = "Import";

    /// <summary>Blokada pełnego importu (wszystkie źródła) – jeden naraz; import źródeł projektu jej nie bierze.</summary>
    public const string LockName = "import";
    public const string WillImport = "zostanie zaimportowany";

    /// <summary>Kontrola problemu „plik nierozpoznany” (nazwa nie pasuje do maski żadnej definicji) – meta.Problem.Check.</summary>
    public const string UnrecognizedCheck = FileDecisions.UnrecognizedCheck;

    /// <summary>Początek treści problemu pliku nierozpoznanego (Issue.Message).</summary>
    public const string UnrecognizedPrefix = "Plik nierozpoznany: ";
    public const string WillSkip = "zostanie pominięty – bez zmian od ostatniego importu";
    private const string ManualFolderName = "Do_importu";
    public const string NoRabitLocation =
        "Brak aktywnej lokalizacji RABIT – import czyta tylko folder Do_importu; w Administracji zaznacz „Aktywna” przy lokalizacji.";

    /// <summary>Log importu (plik logs\pzl-ev-*.log obok exe): ścieżki, dostęp, decyzje, pełne błędy.</summary>
    private static readonly ILogger Logger = Log.ForContext("Module", "import");

    /// <summary>Kto teraz wykonuje pełny import (blokada wspólna dla wszystkich użytkowników); null – nikt.</summary>
    public LockHolder? RunningImport() => services.Locks.Holder(LockName);

    /// <summary>Blokada trwającego importu (wpis „w toku” w historii) – wolna po zakończeniu albo awarii aplikacji.</summary>
    public static string BatchLock(long batchId) => $"import-batch-{batchId}";

    /// <summary>
    /// Blokada pliku (lokalizacja + nazwa) na czas jego importu – dwa importy (pełny i źródeł projektu albo dwóch
    /// projektów) nie zapisują tego samego pliku jednocześnie; różne pliki importują się równolegle.
    /// </summary>
    public static string FileLock(string location, string fileName) =>
        "import-file-" + FileHash.Sha256(System.Text.Encoding.UTF8.GetBytes($"{location}|{fileName}".ToUpperInvariant()))[..16];

    /// <summary>Aktywne definicje źródeł (wybór źródeł projektu).</summary>
    public IReadOnlyList<SourceDefinitionRow> Definitions() => store.ActiveDefinitions();

    public IReadOnlyList<ImportLocation> Locations() =>
        store.ActiveLocations().Select(l => new ImportLocation(l.Name, WebDavPath.ToUnc(l.Path), false, l.Path))
            .Append(new ImportLocation(ManualFolderName, services.Config.ImportFolder, true, services.Config.ImportFolder))
            .ToList();

    /// <summary>
    /// Sprawdzenie źródeł bez importu: dostęp do każdej lokalizacji, pliki i to, jak zostałyby rozpoznane;
    /// wynik także w logu.
    /// </summary>
    public SourcesCheckResult Check()
    {
        var definitions = store.ActiveDefinitions();
        LogDefinitions(definitions);
        var locations = new List<LocationCheck>();
        var files = new List<FileCheck>();
        if (store.ActiveLocations().Count == 0)
        {
            locations.Add(new LocationCheck("RABIT", "", "", false, NoRabitLocation));
            Logger.Warning(NoRabitLocation);
        }
        foreach (var location in Locations())
        {
            try
            {
                var (found, ignored, subfolders, method) = ListFiles(location);
                var matching = found.Where(f => SourceMatcher.Match(f.Name, definitions) is not null).ToList();
                var newest = matching.Count > 0 ? $" (najnowszy z {matching.Max(f => f.LastWriteTime):yyyy-MM-dd HH:mm})" : "";
                var status = $"dostęp OK ({method}): plików {found.Count}, pasujących do definicji {matching.Count}{newest}" +
                             (ignored.Count > 0 ? $", pominiętych tymczasowych {ignored.Count}" : "") +
                             (subfolders.Count > 0 ? $", podfoldery (import ich nie czyta): {string.Join(", ", subfolders.Take(10))}" : "");
                locations.Add(new LocationCheck(location.Name, location.ConfiguredPath, location.Path, true, status));
                foreach (var file in found)
                {
                    var definition = SourceMatcher.Match(file.Name, definitions);
                    var modified = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
                    var last = definition is null ? null : store.LastSettled(location.Path, file.Name);
                    var recognition = definition is null ? "nierozpoznany" : $"{definition.Code} (prefiks {SourceMatcher.Prefix(definition.Prefix)})";
                    var note = definition is null
                        ? "żaden aktywny prefiks nie pasuje do początku nazwy"
                        : last is not null && last.Size == file.Length && last.ModifiedAt == modified
                            ? WillSkip
                            : TabularFileReader.IsSupported(file.Name) ? WillImport : $"format {file.Extension} nieobsługiwany";
                    files.Add(new FileCheck(location.Name, file.Name, file.Length, modified, recognition, note, definition is not null));
                    Logger.Information("Sprawdzenie: {Location} / {File} ({Size} B, {Modified:u}) → {Recognition}; {Note}",
                        location.Name, file.Name, file.Length, modified, recognition, note);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                var status = $"BRAK DOSTĘPU: {ex.GetType().Name}: {ex.Message}" + (WebDavPath.IsWebDav(location.Path) ? $" {WebDavPath.AccessHint}" : "");
                locations.Add(new LocationCheck(location.Name, location.ConfiguredPath, location.Path, false, status));
                Logger.Error(ex, "Sprawdzenie: lokalizacja {Location} niedostępna ({Path})", location.Name, location.Path);
            }
        }
        return new SourcesCheckResult(locations, files);
    }

    /// <summary>
    /// Pliki lokalizacji (bez podfolderów), pliki tymczasowe pominięte; zapis do logu. Brak dostępu = wyjątek.
    /// SharePoint: najpierw lista przez HTTPS z sesją bramy z okna logowania (SharePointListing – bez usługi WebClient),
    /// a gdy się nie uda – ścieżka UNC (WebDAV przez usługę WebClient).
    /// </summary>
    private (List<SourceFile> Files, List<string> Ignored, List<string> Subfolders, string Method) ListFiles(ImportLocation location)
    {
        Logger.Information("Lokalizacja {Location}: zapisana ścieżka {Configured}, czytana ścieżka {Path}", location.Name, location.ConfiguredPath, location.Path);
        List<SourceFile>? all = null;
        List<string> subfolders = [];
        var method = location.IsManualFolder ? "folder" : "WebDAV (usługa WebClient)";
        if (!location.IsManualFolder && SharePointAddress.Parse(location.ConfiguredPath) is { } address)
        {
            try
            {
                using var reader = listing?.Invoke() ?? new SharePointListing();
                (all, subfolders) = reader.List(address, location.Path);
                method = "HTTPS (sesja z logowania w aplikacji)";
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException or System.Xml.XmlException)
            {
                Logger.Warning("Lokalizacja {Location}: lista przez HTTPS nieudana ({Error}) – odczyt ścieżki UNC (WebDAV)", location.Name, ex.Message);
            }
        }
        if (all is null)
        {
            if (location.IsManualFolder)
                Directory.CreateDirectory(location.Path);
            var dir = new DirectoryInfo(location.Path);
            if (!dir.Exists)
                throw new DirectoryNotFoundException("folder nie istnieje albo brak dostępu (Directory.Exists = false)");
            List<FileInfo> found;
            (found, subfolders) = FolderEntries.List(dir.FullName);
            all = found.Select(SourceFile.From).ToList();
        }
        var ignored = all.Where(f => SourceMatcher.IsIgnored(f.Name)).Select(f => f.Name).ToList();
        var files = all.Where(f => !SourceMatcher.IsIgnored(f.Name)).ToList();
        Logger.Information("Lokalizacja {Location} ({Method}): plików {Count} ({Files}); pominięte tymczasowe: {Ignored}; podfoldery: {Subfolders}",
            location.Name, method, files.Count, string.Join(", ", files.Select(f => f.Name)), string.Join(", ", ignored), string.Join(", ", subfolders));
        return (files, ignored, subfolders, method);
    }

    private static void LogDefinitions(IReadOnlyList<SourceDefinitionRow> definitions) =>
        Logger.Information("Aktywne definicje źródeł: {Definitions}",
            definitions.Count == 0 ? "BRAK" : string.Join("; ", definitions.Select(d => $"{d.Code}: prefiks '{d.Prefix}', parser {(d.Parser.Length == 0 ? "brak" : d.Parser)}")));

    /// <summary>
    /// Import ze wszystkich lokalizacji. Tylko jedna osoba naraz (blokada operacji): gdy import trwa u kogoś
    /// innego – wynik z NotStarted. Wpis „w toku” w historii od początku importu.
    /// </summary>
    /// <summary>
    /// Zakończony import ocenia wszystkie pliki od nowa (plik z błędem nie trafia do bazy, więc jest czytany ponownie),
    /// więc problemy wcześniejszych importów są nieaktualne – rozwiązane automatycznie; to, co nadal jest błędne, ma
    /// problem w bieżącym imporcie. Przerwany import niczego nie rozwiązuje.
    /// </summary>
    private void ResolveEarlierProblems(long batchId, string reference)
    {
        var stale = services.Problems.Open()
            .Where(p => p.Area == Area && p.Reference is { } r && r.StartsWith(ImportBatchRow.ProblemReferencePrefix, StringComparison.Ordinal) && r != reference)
            .Select(p => p.Id)
            .ToList();
        var resolved = services.Problems.Resolve(stale, $"nieaktualny – stan z importu #{batchId}");
        if (resolved > 0)
            Logger.Information("Import #{Batch}: rozwiązane problemy wcześniejszych importów: {Count}", batchId, resolved);
    }

    /// <param name="sources">Kody definicji źródeł do importu (import źródeł projektu); null – pełny import wszystkich źródeł.</param>
    public ImportRunResult Run(IProgress<ImportProgress>? progress = null, CancellationToken cancellation = default, IReadOnlySet<string>? sources = null) =>
        Run(progress, cancellation, sources, complete: false);

    /// <summary>Import źródeł; complete – „wszystko albo nic”.</summary>
    /// <param name="complete">Import „wszystko albo nic” (przebieg): plik z błędem, lokalizacja niedostępna albo przerwanie – wszystkie pliki
    /// zapisane w tym imporcie są wycofywane (Withdraw; decyzja „wycofany”) – tylko kompletny zestaw plików daje poprawną kalkulację.</param>
    public ImportRunResult Run(IProgress<ImportProgress>? progress, CancellationToken cancellation, IReadOnlySet<string>? sources, bool complete) =>
        Run(progress, cancellation, sources, complete, forced: null);

    /// <summary>
    /// Wymuszony import jednego pliku (ekran Import RABIT, przycisk przy pliku po „Sprawdź źródła”): tylko ten plik lokalizacji,
    /// także gdy bez zmian od ostatniego importu (te same metadane) – plik jest pobierany i czytany od nowa. Treść identyczna
    /// z zapisaną wersją pozostaje duplikatem (wersja pliku jest jedna na treść; zatwierdzone przebiegi czytają zapisane wersje).
    /// Ta sama blokada, wpis importu i dziennik co pełny import; problemy wcześniejszych importów nie są rozwiązywane.
    /// </summary>
    public ImportRunResult RunFile(string location, string fileName, IProgress<ImportProgress>? progress = null, CancellationToken cancellation = default) =>
        Run(progress, cancellation, null, complete: false, forced: (location, fileName));

    /// <summary>
    /// Usunięcie zapisanej wersji pliku z danymi kanonicznymi i zestawieniem ACTUALS (ekran Import RABIT, „Usuń” przy ostatnich
    /// danych): pod blokadą importu (nie w trakcie importu), wpis w dzienniku. Plik wraca przy kolejnym imporcie; odczyty
    /// biorą poprzednią wersję pliku (jeśli jest) – także koszty stanu zatwierdzonego programu; zestawienie przypięte
    /// w przebiegach jest kopią i się nie zmienia.
    /// Null – usunięto; inaczej powód odmowy.
    /// </summary>
    public string? DeleteFile(long fileId)
    {
        using var lease = services.Locks.TryAcquire(LockName, out var holder);
        if (lease is null)
            return $"Nie usunięto – trwa import: {holder!.Text}.";
        if (store.File(fileId) is not { } file)
            return "Nie usunięto – tej wersji pliku nie ma już w bazie.";
        store.DeleteFile(fileId, $"usunięty ręcznie ({services.User.Account}, {services.Clock.Now:yyyy-MM-dd HH:mm})");
        var text = $"Usunięto dane pliku {file.Location} / {file.FileName} (wersja #{fileId} z importu #{file.BatchId}, {file.RowCount} wierszy) – plik wróci przy kolejnym imporcie";
        services.Journal.Add(Area, text);
        Logger.Warning("{Text} ({User})", text, services.User.Account);
        return null;
    }

    private ImportRunResult Run(IProgress<ImportProgress>? progress, CancellationToken cancellation, IReadOnlySet<string>? sources, bool complete,
        (string Location, string FileName)? forced)
    {
        IDisposable? lease = null;
        if (sources is null)
        {
            lease = services.Locks.TryAcquire(LockName, out var holder);
            if (lease is null)
            {
                var busy = $"Import nie rozpoczęty – trwa import: {holder!.Text}.";
                Logger.Warning(busy);
                return new ImportRunResult(0, [], [Issue.Warning(busy, "import")], false) { NotStarted = busy };
            }
        }
        using var full = lease;

        store.AbandonRunning(services.Clock.Now, id => services.Locks.Holder(BatchLock(id)) is not null);
        var definitions = store.ActiveDefinitions();
        var batchId = store.BeginBatch(services.Clock.Now, services.User.Account, Environment.MachineName, services.AppVersion);
        using var alive = services.Locks.TryAcquire(BatchLock(batchId), out _);
        if (alive is null)
        {
            // Bez blokady „żyje” inny import uznałby ten za przerwany i usunął pliki w trakcie zapisu.
            var refused = $"Import #{batchId} nie rozpoczęty – nie udało się założyć blokady importu w folderze {services.Config.RabitFolder}.";
            Logger.Error(refused);
            store.FinishBatch(batchId, services.Clock.Now, 0, 0, 0, 0, 0, 0, ImportBatchStatus.Abandoned);
            return new ImportRunResult(batchId, [], [Issue.Error(refused, "import")], false) { NotStarted = refused };
        }
        var scope = forced is { } one ? $" – wymuszony import pliku {one.Location} / {one.FileName}"
            : sources is null ? "" : $" – źródła: {string.Join(", ", sources.Order())}";
        services.Journal.Add(Area, $"Import #{batchId} rozpoczęty ({services.User.Account}, {Environment.MachineName}){scope}");
        Logger.Information("Import #{Batch} start – {User} na {Machine}, wersja {Version}", batchId, services.User.Account, Environment.MachineName, services.AppVersion);
        progress?.Report(new ImportProgress($"Import #{batchId} rozpoczęty…", BatchId: batchId));
        LogDefinitions(definitions);
        using var fetch = downloader?.Invoke() ?? new FileDownloader();
        fetch.CleanStale();
        var reference = ImportBatchRow.ProblemReference(batchId);
        var results = new List<FileResult>();
        var issues = new List<Issue>();
        var cancelled = false;
        // Źródła z plikami, których import nie przetworzył (przerwanie) – zestaw tych źródeł niekompletny.
        var unfinished = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Problem(string check, Issue issue)
        {
            issues.Add(issue);
            services.Problems.Add(Area, check, issue, reference);
        }

        if (store.ActiveLocations().Count == 0 && forced is null)
        {
            Logger.Warning(NoRabitLocation);
            Problem("brak lokalizacji RABIT", Issue.Warning(NoRabitLocation, "RABIT"));
        }

        var targets = Locations().Where(l => forced is not { } f || string.Equals(l.Name, f.Location, StringComparison.OrdinalIgnoreCase)).ToList();
        if (forced is { } wanted && targets.Count == 0)
            Problem("brak pliku", Issue.Error($"Nie ma lokalizacji {wanted.Location} – sprawdź źródła ponownie.", wanted.Location));
        // Import źródeł programu: program jest zwykle w jednej lokalizacji – najpierw ta, w której ostatnio były pliki jego źródeł;
        // gdy wszystkie źródła programu mają już pliki, pozostałe lokalizacje nie są sprawdzane (często bez dostępu).
        var program = sources is not null && forced is null;
        if (program)
            targets = ProgramOrder(targets, store.SourceLocations(sources!));
        var unavailable = new List<(string Location, string Message)>();
        bool AllFound() => sources!.All(s => results.Any(r => string.Equals(r.SourceCode, s, StringComparison.OrdinalIgnoreCase)));
        for (var index = 0; index < targets.Count; index++)
        {
            var location = targets[index];
            if (cancellation.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }
            if (program && index > 0 && AllFound())
            {
                var rest = targets.Skip(index).Select(l => l.Name).ToList();
                Logger.Information("Import #{Batch}: wszystkie źródła programu znalezione – lokalizacje {Rest} nie sprawdzane", batchId, string.Join(", ", rest));
                progress?.Report(new ImportProgress($"Źródła programu znalezione – pozostałe lokalizacje ({string.Join(", ", rest)}) nie sprawdzane"));
                break;
            }

            List<SourceFile> files;
            try
            {
                (files, _, var subfolders, _) = ListFiles(location);
                if (files.Count == 0 && subfolders.Count > 0)
                    Problem("pliki w podfolderach", Issue.Warning(
                        $"Brak plików w folderze lokalizacji, są podfoldery: {string.Join(", ", subfolders.Take(10))} – import nie czyta podfolderów; wskaż w Administracji folder z plikami.",
                        location.Name));
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                Logger.Error(ex, "Lokalizacja {Location} niedostępna ({Path})", location.Name, location.Path);
                var hint = WebDavPath.IsWebDav(location.Path) ? $" {WebDavPath.AccessHint}" : "";
                var message = $"Lokalizacja niedostępna: {ex.GetType().Name}: {ex.Message} ({location.Path}).{hint}";
                if (program)
                    unavailable.Add((location.Name, message));   // błąd tylko wtedy, gdy źródłom programu zabraknie plików (niżej)
                else
                    Problem("lokalizacja niedostępna", Issue.Error(message, location.Name));
                progress?.Report(new ImportProgress($"{location.Name}: niedostępna"));
                continue;
            }
            if (forced is { } single)
            {
                files = files.Where(f => string.Equals(f.Name, single.FileName, StringComparison.OrdinalIgnoreCase)).ToList();
                if (files.Count == 0)
                    Problem("brak pliku", Issue.Error($"Nie ma pliku {single.FileName} w lokalizacji – sprawdź źródła ponownie.", location.Name));
            }

            var position = 0;
            foreach (var file in files)
            {
                position++;
                if (cancellation.IsCancellationRequested)
                {
                    cancelled = true;
                    unfinished.UnionWith(files.Skip(position - 1).Select(f => SourceMatcher.Match(f.Name, definitions)?.Code).OfType<string>());
                    break;
                }
                if (sources is not null && !sources.Contains(SourceMatcher.Match(file.Name, definitions)?.Code ?? ""))
                    continue;   // import źródeł projektu – pozostałe pliki nie są jego sprawą
                var label = $"[{results.Count + 1}] {location.Name} / {file.Name}";
                FileResult result;
                using (var stage = new StageReporter(text => progress?.Report(new ImportProgress($"{label}: {text}", null, location.Name, file.Name, text))))
                {
                    try
                    {
                        result = ImportFile(batchId, location, file, definitions, fetch, Problem, stage, cancellation, force: forced is not null);
                    }
                    catch (Exception ex) when (cancellation.IsCancellationRequested && ex is not OutOfMemoryException)
                    {
                        Logger.Warning("Plik {Location} / {File}: import przerwany przez użytkownika ({Stages})", location.Name, file.Name, stage.Summary);
                        stage.Dispose();
                        progress?.Report(new ImportProgress($"{label}: przerwany", null, location.Name, file.Name, "przerwany – plik nie zapisany"));
                        cancelled = true;
                        unfinished.UnionWith(files.Skip(position - 1).Select(f => SourceMatcher.Match(f.Name, definitions)?.Code).OfType<string>());
                        break;
                    }
                    Logger.Information("Plik {Location} / {File}: etapy – {Stages}", location.Name, file.Name, stage.Summary);
                }
                results.Add(result);
                progress?.Report(new ImportProgress($"[{results.Count}] {location.Name} / {file.Name}: {result.Decision}", null, location.Name, file.Name,
                    $"{result.Decision} – {result.Description}"));
            }
            if (cancelled)
                break;
        }

        if (unavailable.Count > 0)
        {
            // Program: lokalizacja bez dostępu nie przeszkadza, gdy pliki wszystkich źródeł programu są w innej.
            var found = !cancelled && AllFound();
            foreach (var (name, message) in unavailable)
                Problem("lokalizacja niedostępna", found
                    ? Issue.Warning($"{message} Pominięta – pliki wszystkich źródeł programu są w innej lokalizacji.", name)
                    : Issue.Error(message, name));
        }
        int Count(string decision) => results.Count(r => r.Decision == decision);
        if (complete && !cancelled && sources is not null)
            // Przebieg: każde źródło programu musi mieć pliki w lokalizacjach – bez nich dane źródła byłyby niekompletne.
            foreach (var missing in sources.Where(s => !results.Any(r => string.Equals(r.SourceCode, s, StringComparison.OrdinalIgnoreCase))).Order())
                Problem("brak plików źródła", Issue.Error($"Źródło {missing}: brak plików w lokalizacjach (prefiks definicji źródła) – zestaw niekompletny", "import"));
        var failed = Count(FileDecisions.Error) > 0 || issues.Any(i => i.Level == Shared.Models.Pipeline.CheckLevel.Error);
        var status = cancelled ? "przerwany" : failed ? "zakończony z błędami" : "zakończony";
        if (complete && (failed || cancelled) && Count(FileDecisions.Imported) > 0)
        {
            // Przebieg – zestaw plików niekompletny: wszystkie zapisane pliki tego importu wycofane (przebieg nie może liczyć na części plików).
            var reason = cancelled ? "import przerwany" : $"błędy w zestawie plików ({Count(FileDecisions.Error)} plików z błędem)";
            Withdraw(null, reason);
            status = "wycofany – zestaw niekompletny";
        }
        else if (!complete)
        {
            // Import RABIT i import źródeł projektu – kompletny zestaw każdego źródła (prefiksu): plik źródła z błędem albo nieprzetworzony
            // (przerwanie) – pliki tego źródła zapisane w tym imporcie wycofane; pozostałe źródła zostają.
            var broken = results.Where(r => r.Decision == FileDecisions.Error).Select(r => r.SourceCode).OfType<string>()
                .Concat(unfinished).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var partial = results.Where(r => r.Decision == FileDecisions.Imported && r.SourceCode is { } code && broken.Contains(code))
                .Select(r => r.SourceCode!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (partial.Count > 0)
            {
                Withdraw(partial, cancelled ? "import przerwany przed końcem plików źródła" : "błąd innego pliku tego samego źródła");
                if (!cancelled)
                    status = "zakończony z błędami – wycofane źródła niekompletne";
            }
        }

        void Withdraw(IReadOnlySet<string>? only, string reason)
        {
            var withdrawn = store.Withdraw(batchId, $"wycofany: {reason} – zapisywany jest tylko kompletny zestaw", only);
            results = results.Select(r => r.Decision == FileDecisions.Imported && (only is null || r.SourceCode is { } code && only.Contains(code))
                ? r with { Decision = FileDecisions.Withdrawn, Description = $"{r.Description} – wycofany ({reason})" } : r).ToList();
            var scope = only is null ? "" : $" (źródła: {string.Join(", ", only.Order())})";
            Problem("zestaw niekompletny", Issue.Error(
                $"Wycofano {withdrawn} zapisanych plików importu #{batchId}{scope} – {reason}; tylko kompletny zestaw plików daje poprawną kalkulację. Popraw pliki i zaimportuj ponownie.",
                "import"));
            Logger.Warning("Import #{Batch}: zestaw niekompletny{Scope} – wycofano {Withdrawn} plików ({Reason})", batchId, scope, withdrawn, reason);
        }
        store.FinishBatch(batchId, services.Clock.Now, results.Count, Count(FileDecisions.Imported), Count(FileDecisions.Skipped),
            Count(FileDecisions.Duplicate), Count(FileDecisions.Unrecognized), Count(FileDecisions.Error), status);

        var run = new ImportRunResult(batchId, results, issues, cancelled);
        services.Journal.Add(Area, $"Import #{batchId}{scope}: {run.Summary}");
        if (!cancelled && sources is null && forced is null)
            ResolveEarlierProblems(batchId, reference);
        Logger.Information("Import #{Batch} koniec: {Summary}", batchId, run.Summary);
        return run;
    }

    /// <summary>
    /// Kolejność lokalizacji importu źródeł programu: najpierw te, w których ostatnio były pliki jego źródeł (known – ścieżki od ostatnio
    /// widzianej), potem pozostałe w dotychczasowej kolejności (RABIT, na końcu folder importu ręcznego).
    /// </summary>
    public static List<ImportLocation> ProgramOrder(IReadOnlyList<ImportLocation> locations, IReadOnlyList<string> known)
    {
        int Rank(ImportLocation location)
        {
            var at = known.Select((path, i) => (path, i)).FirstOrDefault(x => string.Equals(x.path, location.Path, StringComparison.OrdinalIgnoreCase));
            return at.path is null ? int.MaxValue : at.i;
        }
        return locations.Select((l, i) => (l, i)).OrderBy(x => Rank(x.l)).ThenBy(x => x.i).Select(x => x.l).ToList();
    }

    /// <param name="downloader">Pobieranie plików bieżącego importu – lokalne dla wywołania Run: instancja ImportService (kontrakt
    /// ISourceImport) jest wspólna dla przebiegów różnych projektów, które importują równolegle.</param>
    private FileResult ImportFile(long batchId, ImportLocation location, SourceFile file, IReadOnlyList<SourceDefinitionRow> definitions,
        FileDownloader downloader, Action<string, Issue> problem, StageReporter stage, CancellationToken cancellation, bool force = false)
    {
        var modified = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
        string? sha = null;
        string? sourceCode = null;
        int? rows = null;
        string decision;
        string description;

        try
        {
            var definition = SourceMatcher.Match(file.Name, definitions);
            var last = definition is null ? null : store.LastSettled(location.Path, file.Name);
            if (definition is null)
            {
                decision = FileDecisions.Unrecognized;
                description = "brak pasującego prefiksu w definicjach źródeł – plik nie jest importowany";
                problem(UnrecognizedCheck, Issue.Warning($"{UnrecognizedPrefix}{file.Name}", location.Name));
            }
            else if (!force && last is not null && last.Size == file.Length && last.ModifiedAt == modified)
            {
                sourceCode = definition.Code;
                sha = last.Sha256;
                decision = FileDecisions.Skipped;
                description = "bez zmian od poprzedniego importu (te same metadane)";
            }
            else
            {
                sourceCode = definition.Code;
                using var fileLease = services.Locks.TryAcquire(FileLock(location.Path, file.Name), out var holder);
                if (fileLease is null)
                {
                    decision = FileDecisions.Skipped;
                    description = $"importuje go teraz inny import: {holder?.Text ?? "?"}";
                }
                else
                    (decision, description, sha, rows) = ImportContent(batchId, location, file, modified, definition, downloader, problem, stage, cancellation);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException && !cancellation.IsCancellationRequested)
        {
            // Błąd jednego pliku (uszkodzony Excel, brak dostępu, format) nie zatrzymuje importu pozostałych.
            Logger.Error(ex, "Plik {Location} / {File}: błąd", location.Name, file.Name);
            var hint = ex is IOException && WebDavPath.IsWebDav(location.Path) ? $" {WebDavPath.SizeLimitHint}"
                : SqlDatabase.IsDeadlock(ex) ? $" (zakleszczenie w bazie z inną sesją powtórzyło się {DeadlockAttempts} razy – zapis wycofany; zaimportuj plik ponownie)"
                : "";
            decision = FileDecisions.Error;
            description = $"{ex.GetType().Name}: {ex.Message}{hint}";
            problem("błąd pliku", Issue.Error($"{file.Name}: {ex.Message}{hint}", location.Name));
        }

        store.RecordSeen(new SourceFileSeenRow(0, batchId, location.Path, file.Name, file.Length, modified, sha, decision, sourceCode, rows, description));
        Logger.Information("Plik {Location} / {File} ({Size} B, {Modified:u}): {Decision} – źródło {Source}; {Description}",
            location.Name, file.Name, file.Length, modified, decision, sourceCode ?? "-", description);
        return new FileResult(location.Name, file.Name, decision, sourceCode, rows, description);
    }

    /// <summary>
    /// Nowa treść pliku, etapami widocznymi na ekranie:
    /// 1) pobranie na dysk lokalny (HTTPS albo WebDAV, SHA-256 w trakcie) – dalsze odczyty z dysku, nie z sieci;
    /// 2) duplikat (ten sam SHA-256), nagłówek i parser – kolumny parsera obecne w pliku;
    /// 3) jeden przebieg pliku: wpis pliku ze stanem „w toku”, wiersze czytane i parsowane w osobnym wątku i jednocześnie
    ///    zapisywane do CAN_Row paczkami zatwierdzanymi osobno (odczyty widzą plik dopiero w stanie „utworzone”); błąd
    ///    wartości, puste pole wymagane albo niezgodne sumy kwot (z kolumn pliku i z wartości pól) – wiersze i wpis pliku są
    ///    usuwane: plik nie trafia do bazy (decyzja „błąd”, problem w rejestrze) i przy kolejnym imporcie jest pobierany
    ///    ponownie;
    /// 4) kontrola w bazie (liczba wierszy i sumy po zapisie) i stan „utworzone”; niezgodność usuwa wiersze i wpis pliku.
    /// Treść pliku nie jest przechowywana – po imporcie plik lokalny jest usuwany, dane są w CAN_Row.
    /// </summary>
    private (string Decision, string Description, string? Sha, int? Rows) ImportContent(long batchId, ImportLocation location, SourceFile file,
        DateTimeOffset modified, SourceDefinitionRow definition, FileDownloader downloader, Action<string, Issue> problem, StageReporter stage, CancellationToken cancellation)
    {
        if (!TabularFileReader.IsSupported(file.Name))
            throw new NotSupportedException($"format {file.Extension} nieobsługiwany (dozwolone: xlsx, xlsm, csv, txt)");

        stage.Start(StageDownload);
        using var local = downloader.Download(location, file, stage.Detail, cancellation);
        Logger.Information("Plik {Location} / {File}: pobrany na dysk ({Method}) – {Megabytes} MB w {Elapsed} ({Speed} MB/s)", location.Name, file.Name,
            local.Method, StageReporter.Megabytes(local.Size), StageReporter.Seconds(local.Elapsed),
            StageReporter.Megabytes((long)(local.Size / Math.Max(local.Elapsed.TotalSeconds, 0.001))));
        var sha = local.Sha256;

        cancellation.ThrowIfCancellationRequested();
        stage.Start(StageCheck);
        if (store.FindByHash(sha) is { } existing)
            return (FileDecisions.Duplicate, DuplicateText(existing), sha, null);
        var source = TabularFileReader.OpenFile(local.Path);
        var signature = HeaderSignature.Compute(source.Headers);
        RowMapper? mapper = null;
        if (definition.Parser != SourceParsers.None)
        {
            var parser = store.ActiveParser(definition.Parser);
            if (parser is null)
            {
                var notReady = $"parser {definition.Parser} definicji {definition.Code} nie istnieje albo jest nieaktywny";
                problem("parser", Issue.Error($"{file.Name}: {notReady} – plik nie zapisany w bazie; popraw w Administracji i zaimportuj ponownie", location.Name));
                return (FileDecisions.Error, $"{notReady} – nie zapisany", sha, null);
            }
            mapper = MappedParser.Prepare(parser, source.Headers);
            if (mapper.MissingColumns.Count > 0)
            {
                var layout = $"brak kolumn parsera {parser.Code}: {string.Join(", ", mapper.MissingColumns)}";
                problem("układ kolumn", Issue.Error(
                    $"{file.Name}: {layout} – plik nie zapisany w bazie; popraw kolumny parsera w Administracji (Parsery) i zaimportuj ponownie",
                    location.Name));
                return (FileDecisions.Error, $"{layout} – nie zapisany", sha, null);
            }
        }

        var fileRow = new SourceFileRow(
            0, sha, location.Path, file.Name, definition.Code, file.Length, modified, source.FileType, source.Sheet, source.Encoding,
            source.Delimiter, source.Headers, signature, 0, batchId, services.Clock.Now, services.User.Account,
            "brak – źródło bez parsera (tylko wersja pliku)", 0, null);
        void Finish(string name) => stage.Start($"{StageFinish} {name}");
        StoredFile? stored;
        int rows;
        if (mapper is null)
        {
            stage.Start(StageCount);
            rows = CountRows(source, stage, cancellation);
            stored = RetryOnDeadlock(_ => store.StoreFile(fileRow with { RowCount = rows }, null, Finish), file.Name, cancellation);
        }
        else
        {
            ContentCheck check = null!;
            try
            {
                stored = RetryOnDeadlock(attempt =>
                {
                    stage.Start(attempt == 1 ? StageRows : $"{StageRows} (ponowienie {attempt}/{DeadlockAttempts} po zakleszczeniu w bazie)");
                    check = new ContentCheck(mapper);
                    return store.StoreFile(fileRow,
                        new CanonicalData(mapper.Parser, mapper.Fields, ReadAhead(check.Read(source, stage, cancellation)), check.Totals), Finish);
                }, file.Name, cancellation);
            }
            catch (ContentRejectedException)
            {
                if (check.Issues.Errors > 0)
                {
                    foreach (var issue in check.Issues.Issues)
                        problem("wartość niezgodna z typem", issue with { Element = $"{file.Name}, {issue.Element}" });
                    return (FileDecisions.Error, $"{check.Issues.Errors} błędów wartości – nie zapisany", sha, check.Rows);
                }
                var differences = check.Differences();
                problem("kontrola przepływu", Issue.Error($"{file.Name}: dane kanoniczne niezgodne z plikiem ({differences}) – plik nie zapisany w bazie", location.Name));
                return (FileDecisions.Error, $"BŁĄD kontroli przepływu ({differences}) – nie zapisany", sha, check.Rows);
            }
            catch (CanonicalFlowException ex)
            {
                problem("kontrola przepływu", Issue.Error($"{file.Name}: {ex.Message} – zapis wycofany", location.Name));
                return (FileDecisions.Error, $"BŁĄD kontroli przepływu w bazie – zapis wycofany ({ex.Message})", sha, check.Rows);
            }
            rows = check.Rows;
        }
        if (stored is null)
        {
            // Ta sama treść zapisana w międzyczasie przez inny import – albo przez niego już wycofana (wtedy plik wraca przy kolejnym imporcie).
            if (store.FindByHash(sha) is { } concurrent)
                return (FileDecisions.Duplicate, DuplicateText(concurrent), sha, null);
            const string withdrawn = "tę samą treść zapisywał równolegle inny import i zapis wycofał – plik nie zapisany, wróci przy kolejnym imporcie";
            problem("zapis równoległy", Issue.Error($"{file.Name}: {withdrawn}", location.Name));
            return (FileDecisions.Error, withdrawn, sha, null);
        }

        var pl = CultureInfo.GetCultureInfo("pl-PL");
        var canonical = mapper is null
            ? "tylko wersja pliku (źródło bez parsera – bez danych)"
            : $"dane kanoniczne ({mapper.Parser.Code}): {stored.CanonicalRows.ToString("#,0", pl)} wierszy" +
              string.Concat(mapper.Fields.Where(f => f.Type == FieldTypes.Decimal).Select(f => $", suma {f.Column} {PolishNumber.ToDisplay(stored.Sums[f.Field])}"));
        var extra = mapper is { ExtraColumns.Count: > 0 } ? $"; kolumny spoza parsera (niezapisane): {string.Join(", ", mapper.ExtraColumns)}" : "";
        return (FileDecisions.Imported, $"{definition.Code}, {rows.ToString("#,0", pl)} wierszy; {canonical}{extra}", sha, rows);
    }

    /// <summary>
    /// Zapis pliku (jedna transakcja) z ponowieniem po zakleszczeniu w bazie: SQL Server wycofuje wtedy transakcję jako
    /// ofiarę (błąd 1205) i zaleca jej powtórzenie – do DeadlockAttempts prób z przerwą 2, 4 s; plik jest czytany ponownie
    /// z dysku lokalnego. Inne błędy i ostatnia nieudana próba – bez zmian (decyzja „błąd”).
    /// </summary>
    private static T RetryOnDeadlock<T>(Func<int, T> save, string fileName, CancellationToken cancellation)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return save(attempt);
            }
            catch (Exception ex) when (attempt < DeadlockAttempts && SqlDatabase.IsDeadlock(ex) && !cancellation.IsCancellationRequested)
            {
                Logger.Warning("Plik {File}: zakleszczenie w bazie przy zapisie (próba {Attempt} z {Attempts}) – zapis wycofany, ponowienie: {Error}",
                    fileName, attempt, DeadlockAttempts, ex.Message);
                cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(2 * attempt));
            }
        }
    }

    /// <summary>Liczba wierszy danych źródła bez parsera (postęp na ekranie).</summary>
    private static int CountRows(TabularSource source, StageReporter stage, CancellationToken cancellation)
    {
        var rows = 0;
        foreach (var _ in source.Rows())
        {
            if ((++rows & 0x3FFF) == 0)
            {
                cancellation.ThrowIfCancellationRequested();
                stage.Detail($"{StageReporter.Count(rows)} wierszy");
            }
        }
        stage.Detail($"{StageReporter.Count(rows)} wierszy", final: true);
        return rows;
    }

    /// <summary>
    /// Przebieg pliku przez parser: liczba wierszy, błędy wartości (do 20 opisów), sumy kwot z tekstu kolumn pliku i z wartości
    /// pól po parsowaniu – to samo parsowanie liczb (PolishNumber), więc sumy wykrywają błędy mapowania wierszy, a nie błędy
    /// parsowania liczb; niezależna jest kontrola w bazie (SqlImportStore.Verify). Wiersze do zapisu – do pierwszego
    /// błędu (dalej plik jest tylko sprawdzany, a zapis zostanie wycofany).
    /// </summary>
    private sealed class ContentCheck(RowMapper mapper)
    {
        private readonly List<(ParserField Field, int Position)> _decimals =
            mapper.Fields.Select((f, i) => (Field: f, Position: i)).Where(x => x.Field.Type == FieldTypes.Decimal).ToList();
        private readonly Dictionary<string, decimal> _raw = mapper.Fields.Where(f => f.Type == FieldTypes.Decimal).ToDictionary(f => f.Field, _ => 0m);
        private readonly Dictionary<string, decimal> _canonical = mapper.Fields.Where(f => f.Type == FieldTypes.Decimal).ToDictionary(f => f.Field, _ => 0m);

        public int Rows { get; private set; }

        public IssueCollector Issues { get; } = new();

        public IEnumerable<CanonicalRow> Read(TabularSource source, StageReporter stage, CancellationToken cancellation)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var cells in source.Rows())
            {
                Rows++;
                if ((Rows & 0x3FF) == 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    stage.Detail(Progress(watch.Elapsed));
                }
                var values = mapper.Map(cells, Rows, Issues);
                foreach (var (field, position) in _decimals)
                {
                    var index = mapper.Indexes[position];
                    if (index < cells.Length && PolishNumber.TryParse(MappedParser.Clean(cells[index]), out var value))
                        _raw[field.Field] += Math.Round(value, MappedParser.DecimalPlaces, MidpointRounding.AwayFromZero);
                    if (values?[position] is decimal parsed)
                        _canonical[field.Field] += parsed;
                }
                if (values is not null && Issues.Errors == 0)
                    yield return new CanonicalRow(Rows, values);
            }
            cancellation.ThrowIfCancellationRequested();   // przerwanie przed zatwierdzeniem zapisu
            stage.Detail(Progress(watch.Elapsed) + (Issues.Errors > 0 ? $", błędów wartości: {Issues.Errors}" : ""), final: true);
        }

        /// <summary>Kwoty niezgodne między kolumnami pliku a wartościami pól; pusty – zgodne.</summary>
        public string Differences() =>
            string.Join(", ", _decimals.Where(d => _raw[d.Field.Field] != _canonical[d.Field.Field])
                .Select(d => $"suma {mapper.Columns[d.Position]} {_raw[d.Field.Field]}/{_canonical[d.Field.Field]}"));

        /// <summary>Po przesłaniu wierszy: oczekiwane w bazie albo ContentRejectedException (zapis wycofany).</summary>
        public CanonicalTotals Totals()
        {
            if (Issues.Errors > 0)
                throw new ContentRejectedException($"{Issues.Errors} błędów wartości");
            if (Differences() is { Length: > 0 } differences)
                throw new ContentRejectedException($"kontrola przepływu: {differences}");
            return new CanonicalTotals(Rows, _canonical);
        }

        private string Progress(TimeSpan elapsed) =>
            $"{StageReporter.Count(Rows)} wierszy" + (elapsed.TotalSeconds >= 1 ? $" ({StageReporter.Count((long)(Rows / elapsed.TotalSeconds))} wierszy/s)" : "");
    }

    /// <summary>
    /// Odczyt z wyprzedzeniem: wiersze czytane i parsowane w osobnym wątku (bufor 20 000 wierszy), a zapis do bazy w tym
    /// samym czasie pobiera je z bufora – czas pliku to dłuższy z obu, nie ich suma. Błąd odczytu przechodzi do zapisu;
    /// przerwany zapis zatrzymuje odczyt.
    /// </summary>
    private static IEnumerable<T> ReadAhead<T>(IEnumerable<T> source, int capacity = 20_000)
    {
        using var buffer = new System.Collections.Concurrent.BlockingCollection<T>(capacity);
        using var stop = new CancellationTokenSource();
        Exception? error = null;
        var reader = Task.Run(() =>
        {
            try
            {
                foreach (var item in source)
                    buffer.Add(item, stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                // zapis przerwany – odczyt niepotrzebny
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                buffer.CompleteAdding();
            }
        });
        try
        {
            foreach (var item in buffer.GetConsumingEnumerable())
                yield return item;
            reader.Wait();
            if (error is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        }
        finally
        {
            stop.Cancel();
            reader.Wait();
        }
    }

    private static string DuplicateText(SourceFileRow existing) =>
        $"treść już zaimportowana jako {existing.FileName} ({existing.ImportedBy}, {existing.ImportedAt:yyyy-MM-dd HH:mm})";
}
