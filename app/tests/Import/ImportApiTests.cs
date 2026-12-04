using System.Collections.Concurrent;
using System.Text.Json;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Models;
using PzlEv.Modules.Import.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Web;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Import;

/// <summary>Ekran webowy Import RABIT: przebieg ImportApi (logowanie → sprawdzenie → import ze zdarzeniami) na atrapach.</summary>
public class ImportApiTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1));

    private sealed class FakeOperations : IImportOperations
    {
        public LockHolder? Holder { get; set; }

        public TaskCompletionSource? Gate { get; set; }

        public IReadOnlyList<ImportLocation> Locations() =>
            [new("Koszty CES", @"\\sp\RABIT\CES", false, "https://sp/RABIT/CES"), new("Do_importu", @"C:\root\Do_importu", true, @"C:\root\Do_importu")];

        public LockHolder? RunningImport() => Holder;

        public SourcesCheckResult Check() => new(
            [new LocationCheck("Koszty CES", "https://sp/RABIT/CES", @"\\sp\RABIT\CES", true, "dostęp OK")],
            [new FileCheck("Koszty CES", "ACTUALS_M28.xlsx", 1200, At, "ACTUALS", ImportService.WillImport, true),
             new FileCheck("Koszty CES", "notatki.txt", 10, At, "", "nierozpoznany", false)]);

        public ImportRunResult Run(IProgress<ImportProgress>? progress = null, CancellationToken cancellation = default, IReadOnlySet<string>? sources = null)
        {
            progress?.Report(new ImportProgress("Import #9 rozpoczęty…", BatchId: 9));
            progress?.Report(new ImportProgress("[1] notatki", null, "Koszty CES", "notatki.txt", "nierozpoznany – brak pasującego prefiksu"));
            progress?.Report(new ImportProgress("plik", null, "Koszty CES", "ACTUALS_M28.xlsx", "3/4 odczyt i zapis wierszy do bazy"));
            Gate?.Task.Wait(cancellation);
            progress?.Report(new ImportProgress("plik", null, "Koszty CES", "ACTUALS_M28.xlsx", "zaimportowany – 120 wierszy"));
            return new ImportRunResult(9,
                [new FileResult("Koszty CES", "ACTUALS_M28.xlsx", FileDecisions.Imported, "ACTUALS", 120, "120 wierszy"),
                 new FileResult("Koszty CES", "notatki.txt", FileDecisions.Unrecognized, null, null, "brak pasującego prefiksu")],
                [Issue.Warning("Kolumna dodatkowa", "ACTUALS_M28.xlsx"), Issue.Warning(ImportService.UnrecognizedPrefix + "notatki.txt", "Koszty CES")],
                cancellation.IsCancellationRequested);
        }

        public (string Location, string FileName)? Forced { get; private set; }

        public ImportRunResult RunFile(string location, string fileName, IProgress<ImportProgress>? progress = null, CancellationToken cancellation = default)
        {
            Forced = (location, fileName);
            progress?.Report(new ImportProgress("plik", 10, location, fileName, "zaimportowany – 120 wierszy"));
            return new ImportRunResult(10, [new FileResult(location, fileName, FileDecisions.Imported, "ACTUALS", 120, "120 wierszy")], [], false);
        }

        public long? Deleted { get; private set; }

        public string? DeleteFile(long fileId)
        {
            Deleted = fileId;
            return fileId == 404 ? "Nie usunięto – tej wersji pliku nie ma już w bazie." : null;
        }
    }

    private sealed class FakeStore : IImportStore
    {
        public IReadOnlyList<ImportBatchRow> Batches(int count) =>
            [new ImportBatchRow(9, At, At.AddMinutes(3), @"PZL\anowak", "PC1", "0.60.0", 1, 1, 0, 0, 0, 0, "zakończony")];

        public IReadOnlyList<SourceFileSeenRow> Seen(long batchId) =>
            batchId == 9
                ?
                [
                    new SourceFileSeenRow(1, 9, "Koszty CES", "ACTUALS_M28.xlsx", 1200, At, "abc", FileDecisions.Imported, "ACTUALS", 120, "120 wierszy"),
                    new SourceFileSeenRow(2, 9, "Koszty CES", "notatki.txt", 10, At, null, FileDecisions.Unrecognized, null, null, "brak pasującego prefiksu"),
                ]
                : [];

        public IReadOnlyList<SourceDefinitionRow> ActiveDefinitions() => throw new NotSupportedException();
        public ParserRow? ActiveParser(string code) => throw new NotSupportedException();
        public IReadOnlyList<SourceLocationRow> ActiveLocations() => throw new NotSupportedException();
        public long BeginBatch(DateTimeOffset at, string user, string machine, string appVersion) => throw new NotSupportedException();
        public void AbandonRunning(DateTimeOffset at, Func<long, bool> isAlive) => throw new NotSupportedException();
        public SourceFileSeenRow? LastSettled(string location, string fileName) => throw new NotSupportedException();
        public SourceFileRow? FindByHash(string sha256) => throw new NotSupportedException();
        public StoredFile? StoreFile(SourceFileRow file, CanonicalData? canonical, Action<string>? stage = null) => throw new NotSupportedException();
        public void RecordSeen(SourceFileSeenRow seen) => throw new NotSupportedException();
        public int Withdraw(long batchId, string reason, IReadOnlySet<string>? sources = null) => throw new NotSupportedException();
        public IReadOnlyList<SourceFileRow> LatestFiles(int count) => throw new NotSupportedException();
        public bool DeleteFile(long fileId, string reason) => throw new NotSupportedException();
        public void FinishBatch(long batchId, DateTimeOffset at, int files, int imported, int skipped, int duplicates, int unrecognized, int errors, string status) => throw new NotSupportedException();
        public SourceFileRow? File(long fileId) => throw new NotSupportedException();
        public IReadOnlyList<IReadOnlyDictionary<string, object?>> CanonicalRows(ParserRow parser, long fileId) => throw new NotSupportedException();
    }

    private sealed class FakeProblems : IProblemLog
    {
        public void Add(string area, string check, Issue issue, string? reference = null) => throw new NotSupportedException();
        public IReadOnlyList<ProblemRecord> ByReference(string reference) => throw new NotSupportedException();
        public int Resolve(IReadOnlyCollection<long> ids, string resolution) => throw new NotSupportedException();

        public IReadOnlyList<ProblemRecord> Open() =>
        [
            new(1, At, CheckLevel.Warning, ImportService.UnrecognizedCheck, "Import", "Koszty CES", "Plik nierozpoznany: notatki.txt", ImportBatchRow.ProblemReference(9), false),
            new(4, At, CheckLevel.Warning, "pliki w podfolderach", "Import", "Koszty CES", "Pliki w podfolderach są pomijane", ImportBatchRow.ProblemReference(9), false),
            new(2, At, CheckLevel.Error, "plik", "Import", "X.xlsx", "Brak kolumny", ImportBatchRow.ProblemReference(9), false),
            new(3, At, CheckLevel.Error, "plik", "Import", null, "Inny import", ImportBatchRow.ProblemReference(8), false),
        ];
    }

    private static (BridgeRouter Router, ImportApi Api, FakeOperations Ops, ConcurrentQueue<JsonElement> Events) Create(bool signIn = true)
    {
        var ops = new FakeOperations();
        var api = new ImportApi(ops, new FakeStore(), new FakeProblems(), new TestServices().Clock, progress =>
        {
            progress("Logowanie do SharePoint (sp)…");
            return Task.FromResult(signIn);
        });
        var router = new BridgeRouter(ModuleKeys.Import);
        api.Register(router);
        var events = new ConcurrentQueue<JsonElement>();
        router.Send = message => events.Enqueue(JsonDocument.Parse(message).RootElement.Clone());
        return (router, api, ops, events);
    }

    private static async Task<JsonElement> Call(BridgeRouter router, string method, string parameters = "null") =>
        JsonDocument.Parse((await router.HandleAsync($$"""{"kind":"request","id":"r","method":"{{method}}","params":{{parameters}}}"""))!).RootElement;

    private static List<string?> Names(IEnumerable<JsonElement> events) => events.Select(e => e.GetProperty("event").GetString()).ToList();

    [Fact]
    public async Task State_lists_locations_and_import_of_another_person()
    {
        var (router, _, ops, _) = Create();
        ops.Holder = new LockHolder(@"PZL\jkowalski", "PC2", At);

        var state = (await Call(router, "Import.GetState")).GetProperty("result");

        Assert.Equal(2, state.GetProperty("locations").GetArrayLength());
        Assert.True(state.GetProperty("locations")[1].GetProperty("isManualFolder").GetBoolean());
        Assert.Contains("jkowalski", state.GetProperty("runningElsewhere").GetString());
        Assert.Equal(JsonValueKind.Null, state.GetProperty("busy").ValueKind);
        Assert.Equal(9, state.GetProperty("lastBatch").GetProperty("id").GetInt64());   // kiedy był ostatni import
    }

    [Fact]
    public async Task History_and_details_without_unrecognized_files_and_their_problems()
    {
        var router = Create().Router;

        var history = (await Call(router, "Import.GetHistory", """{"count":50}""")).GetProperty("result");
        var details = (await Call(router, "Import.GetBatchDetails", """{"batchId":9}""")).GetProperty("result");
        var bad = await Call(router, "Import.GetBatchDetails", """{"batchId":0}""");

        Assert.Equal(9, history[0].GetProperty("id").GetInt64());
        Assert.Equal(["zaimportowany"], details.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("decision").GetString()));
        var problems = details.GetProperty("problems").EnumerateArray().ToList();
        // błędy najpierw; bez importu #8 i bez problemu pliku nierozpoznanego
        Assert.Equal(["Brak kolumny", "Pliki w podfolderach są pomijane"], problems.Select(p => p.GetProperty("message").GetString()));
        Assert.Equal(BridgeErrorCodes.InvalidParams, bad.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Check_signs_in_then_returns_only_files_matching_definitions()
    {
        var (router, _, _, events) = Create();

        var check = (await Call(router, "Import.CheckSources")).GetProperty("result");
        var state = (await Call(router, "Import.GetState")).GetProperty("result");

        Assert.Equal(1, check.GetProperty("files").GetArrayLength());   // notatki.txt – spoza maski
        Assert.Equal(ImportService.WillImport, check.GetProperty("files")[0].GetProperty("note").GetString());
        Assert.Equal("Import.Progress", events.Single().GetProperty("event").GetString());   // komunikat logowania
        Assert.Equal(1, state.GetProperty("lastCheck").GetProperty("files").GetArrayLength());
    }

    [Fact]
    public async Task Check_cancelled_sign_in_is_an_error_for_the_screen()
    {
        var response = await Call(Create(signIn: false).Router, "Import.CheckSources");

        Assert.Equal("SignInCancelled", response.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Run_publishes_checked_progress_and_completed()
    {
        var (router, api, _, events) = Create();

        var started = await Call(router, "Import.Run");
        await api.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(started.GetProperty("ok").GetBoolean());
        var names = Names(events);
        Assert.Equal("Import.Checked", names[names.IndexOf("Import.Checked")]);
        Assert.True(names.IndexOf("Import.Checked") < names.IndexOf("Import.Completed"));
        var completed = events.Last();
        Assert.Equal("Import.Completed", completed.GetProperty("event").GetString());
        var payload = completed.GetProperty("payload");
        Assert.Equal(9, payload.GetProperty("batchId").GetInt64());
        Assert.Equal(1, payload.GetProperty("imported").GetInt32());
        Assert.Equal(1, payload.GetProperty("files").GetInt32());   // bez pliku nierozpoznanego
        Assert.Equal(["Kolumna dodatkowa"], payload.GetProperty("issues").EnumerateArray().Select(i => i.GetProperty("message").GetString()));
        Assert.DoesNotContain(events, e => e.GetProperty("payload").TryGetProperty("fileName", out var f) && f.GetString() == "notatki.txt");
        var fileEvents = events.Where(e => e.GetProperty("event").GetString() == "Import.Progress" && e.GetProperty("payload").GetProperty("fileName").ValueKind == JsonValueKind.String);
        Assert.Equal("zaimportowany – 120 wierszy", fileEvents.Last().GetProperty("payload").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Run_file_imports_only_the_chosen_file()
    {
        var (router, api, ops, events) = Create();

        var started = await Call(router, "Import.RunFile", """{"location":"Koszty CES","fileName":"ACTUALS_M28.xlsx"}""");
        await api.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        var missing = await Call(router, "Import.RunFile", """{"location":"Koszty CES","fileName":" "}""");

        Assert.True(started.GetProperty("ok").GetBoolean());
        Assert.Equal(("Koszty CES", "ACTUALS_M28.xlsx"), ops.Forced);
        var completed = events.Last().GetProperty("payload");
        Assert.Equal(10, completed.GetProperty("batchId").GetInt64());
        Assert.Equal(1, completed.GetProperty("imported").GetInt32());
        Assert.Equal(BridgeErrorCodes.InvalidParams, missing.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Delete_file_removes_stored_version_or_says_why_not()
    {
        var (router, _, ops, _) = Create();

        var deleted = await Call(router, "Import.DeleteFile", """{"fileId":7}""");
        var gone = await Call(router, "Import.DeleteFile", """{"fileId":404}""");
        var invalid = await Call(router, "Import.DeleteFile", """{"fileId":0}""");

        Assert.True(deleted.GetProperty("result").GetProperty("deleted").GetBoolean());
        Assert.Equal(404, ops.Deleted);
        Assert.False(gone.GetProperty("result").GetProperty("deleted").GetBoolean());
        Assert.StartsWith("Nie usunięto", gone.GetProperty("result").GetProperty("message").GetString());
        Assert.Equal(BridgeErrorCodes.InvalidParams, invalid.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Running_import_is_visible_in_state_blocks_second_operation_and_can_be_cancelled()
    {
        var (router, api, ops, events) = Create();
        ops.Gate = new TaskCompletionSource();

        await Call(router, "Import.Run");
        await WaitFor(() => events.Any(e => e.GetProperty("payload").TryGetProperty("fileName", out var f) && f.ValueKind == JsonValueKind.String));
        var state = (await Call(router, "Import.GetState")).GetProperty("result");
        var second = await Call(router, "Import.CheckSources");
        var cancel = await Call(router, "Import.Cancel");
        await api.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ImportApi.Importing, state.GetProperty("busy").GetString());
        Assert.Equal(9, state.GetProperty("run").GetProperty("batchId").GetInt64());
        Assert.Equal("3/4 odczyt i zapis wierszy do bazy", state.GetProperty("run").GetProperty("files")[0].GetProperty("status").GetString());
        Assert.Equal("Busy", second.GetProperty("error").GetProperty("code").GetString());
        Assert.True(cancel.GetProperty("result").GetBoolean());
        Assert.Equal("Import.Error", events.Last().GetProperty("event").GetString());   // Gate.Wait(anulowany) – wyjątek → Import.Error
        Assert.Equal(JsonValueKind.Null, (await Call(router, "Import.GetState")).GetProperty("result").GetProperty("busy").ValueKind);
    }

    [Fact]
    public async Task Run_refused_while_another_person_imports_and_sign_in_cancel_is_reported()
    {
        var (router, _, ops, _) = Create();
        ops.Holder = new LockHolder(@"PZL\jkowalski", "PC2", At);
        var busy = await Call(router, "Import.Run");
        Assert.Equal("Busy", busy.GetProperty("error").GetProperty("code").GetString());

        var (router2, api2, _, events2) = Create(signIn: false);
        await Call(router2, "Import.Run");
        await api2.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("logowanie do SharePoint anulowane", events2.Last().GetProperty("payload").GetProperty("message").GetString());
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }
}
