using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace PzlEv.Shared.Utils.Ui;

/// <summary>
/// Wątek okna aplikacji: okna systemowe (wybór pliku, logowanie SharePoint, powiadomienia) otwiera się tylko na nim, a metody
/// mostka działają w tle (BridgeRouter). Attach – powłoka przy tworzeniu okna; Owner – okno nadrzędne okien dialogowych.
/// Bez okna (np. przed startem powłoki) – wywołanie od razu w bieżącym wątku.
/// </summary>
public static class UiThread
{
    private static SynchronizationContext? _context;
    private static int _threadId;

    /// <summary>Okno główne – właściciel okien dialogowych; null – przed utworzeniem powłoki.</summary>
    public static IWin32Window? Owner { get; private set; }

    public static void Attach(Form owner)
    {
        _context = SynchronizationContext.Current ?? throw new InvalidOperationException("Brak kontekstu wątku okna (WindowsFormsSynchronizationContext)");
        _threadId = Environment.CurrentManagedThreadId;
        Owner = owner;
    }

    private static bool OnUiThread => _context is null || Environment.CurrentManagedThreadId == _threadId;

    /// <summary>Wywołanie na wątku okna z czekaniem na wynik (z wątku okna – od razu).</summary>
    public static T Invoke<T>(Func<T> action)
    {
        if (OnUiThread)
            return action();
        T result = default!;
        ExceptionDispatchInfo? error = null;
        _context!.Send(_ =>
        {
            try
            {
                result = action();
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        }, null);
        error?.Throw();
        return result;
    }

    /// <summary>Operacja asynchroniczna rozpoczęta na wątku okna (np. logowanie SharePoint przed przebiegiem).</summary>
    public static Task<T> InvokeAsync<T>(Func<Task<T>> action)
    {
        if (OnUiThread)
            return action();
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _context!.Post(async _ =>
        {
            try
            {
                completion.SetResult(await action());
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        }, null);
        return completion.Task;
    }

    /// <summary>Wywołanie na wątku okna bez czekania (np. powiadomienie o zakończeniu przebiegu).</summary>
    public static void Post(Action action)
    {
        if (_context is null)
            action();
        else
            _context.Post(_ => action(), null);
    }
}
