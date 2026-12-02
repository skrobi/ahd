using PzlEv.Modules.WebPreview.Models;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.WebPreview.Services;

/// <summary>
/// Metody mostka ekranu demonstracyjnego – potwierdzają cały łańcuch ekran webowy ↔ C# bez bazy i plików:
/// odczyt danych (Preview.GetRows), operacja w tle ze zdarzeniami Preview.Progress / Preview.Completed / Preview.Error
/// i anulowaniem (Preview.StartTask, Preview.CancelTask), błąd oczekiwany (Preview.Fail).
/// </summary>
public sealed class PreviewApi(TimeSpan stepDelay)
{
    public const int MaxSteps = 50;

    private readonly Lock _lock = new();
    private CancellationTokenSource? _running;
    private string? _taskId;
    private int _sequence;

    /// <summary>Zakończenie ostatniej operacji (testy).</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    public void Register(BridgeRouter router)
    {
        router.Register("Preview.GetRows", _ => Task.FromResult(Rows()));
        router.Register<PreviewTaskRequest, PreviewTaskRef>("Preview.StartTask", (request, _) => Task.FromResult(Start(router, request)));
        router.Register<PreviewTaskRef, bool>("Preview.CancelTask", (task, _) => Task.FromResult(Cancel(task.TaskId)));
        router.Register<bool>("Preview.Fail", _ =>
            throw new BridgeException("DemoError", "Przykładowy błąd z C# – tak ekran pokazuje błąd oczekiwany (np. brak dostępu do źródła)."));
    }

    /// <summary>Stałe dane przykładowe: 137 wierszy, różne statusy i źródła.</summary>
    public static IReadOnlyList<PreviewRow> Rows()
    {
        string[] sources = ["ACTUALS", "CES_COSTS", "P1S_STRUCT", "PROGRESS", "BUDGET"];
        string[] users = ["jkowalski", "anowak", "pwisniewska", "mzielinski"];
        var start = new DateTimeOffset(2026, 11, 30, 6, 0, 0, TimeSpan.FromHours(1));
        return Enumerable.Range(1, 137).Select(i => new PreviewRow(
            i,
            $"Import {1000 + i}",
            sources[i % sources.Length],
            (i % 11, i % 7) switch
            {
                (0, _) => PreviewStatus.Error,
                (_, 0) => PreviewStatus.Warning,
                _ when i == 137 => PreviewStatus.Running,
                _ => PreviewStatus.Ok,
            },
            (i * 7919) % 250_000,
            start.AddHours(-i * 5),
            users[i % users.Length])).ToList();
    }

    private PreviewTaskRef Start(BridgeRouter router, PreviewTaskRequest request)
    {
        if (request.Steps is < 1 or > MaxSteps)
            throw new BridgeException(BridgeErrorCodes.InvalidParams, $"Liczba kroków 1–{MaxSteps}");
        CancellationTokenSource cts;
        string id;
        lock (_lock)
        {
            if (_running is not null)
                throw new BridgeException("Busy", "Operacja demonstracyjna już trwa – poczekaj albo ją anuluj.");
            cts = _running = new CancellationTokenSource();
            id = _taskId = $"demo-{++_sequence}";
        }
        Completion = Task.Run(() => Run(router, request, id, cts));
        return new PreviewTaskRef(id);
    }

    private async Task Run(BridgeRouter router, PreviewTaskRequest request, string id, CancellationTokenSource cts)
    {
        try
        {
            for (var step = 1; step <= request.Steps; step++)
            {
                await Task.Delay(stepDelay, cts.Token);
                if (step == request.FailAtStep)
                    throw new InvalidOperationException($"Krok {step}: przykładowy błąd w trakcie operacji");
                router.Publish("Preview.Progress", new PreviewProgress(id, step, request.Steps, $"Krok {step} z {request.Steps}"));
            }
            router.Publish("Preview.Completed", new PreviewCompleted(id, true, false, $"Zakończono {request.Steps} kroków"));
        }
        catch (OperationCanceledException)
        {
            router.Publish("Preview.Error", new PreviewCompleted(id, false, true, "Anulowano"));
        }
        catch (InvalidOperationException ex)
        {
            router.Publish("Preview.Error", new PreviewCompleted(id, false, false, ex.Message));
        }
        finally
        {
            lock (_lock)
            {
                _running = null;
                _taskId = null;
            }
            cts.Dispose();
        }
    }

    private bool Cancel(string taskId)
    {
        lock (_lock)
        {
            if (_running is null || _taskId != taskId)
                return false;
            _running.Cancel();
            return true;
        }
    }
}
