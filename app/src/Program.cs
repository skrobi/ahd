using System.Reflection;
using System.Windows.Forms;
using Microsoft.Data.SqlClient;
using PzlEv.Shared.Utils.Config;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shell;
using Serilog;

namespace PzlEv;

/// <summary>
/// Start aplikacji: log (obok exe), konfiguracja (pzl-ev.json) → usługi wspólne → migracje bazy → moduły (Shell/ModuleCatalog.cs)
/// → okno główne (Shell/ShellForm.cs). Błąd przed pokazaniem okna – komunikat i zakończenie (bez procesu bez okna).
/// </summary>
public static class Program
{
    private const string Title = "PZL-EV";

    [STAThread]
    public static int Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        // Serilog zapisuje log obok uruchomionego .exe (katalog aplikacji) – sprawdza też prawo zapisu
        // w miejscu uruchomienia (np. na dysku sieciowym).
        var logDir = Path.Combine(AppContext.BaseDirectory, "logs");
        try
        {
            Directory.CreateDirectory(logDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error($"Brak prawa zapisu logu w {logDir}: {ex.Message}", $"{Title} – nie można uruchomić");
            return 1;
        }
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(logDir, "pzl-ev-.log"),
                rollingInterval: RollingInterval.Day,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        Application.ThreadException += (_, e) =>
        {
            Log.Error(e.Exception, "Nieobsłużony wyjątek UI");
            Error(e.Exception.Message, $"{Title} – błąd");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Fatal(e.ExceptionObject as Exception, "Nieobsłużony wyjątek");

        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        version = version.Split('+')[0];
        Log.Information("PZL-EV {Version} start. BaseDirectory={BaseDirectory}", version, AppContext.BaseDirectory);
        // Zapytania SQL: dłuższe niż 200 ms i błędy – do logu; każde zapytanie – osobny log SQL (sql-RRRRMMDD.log, 14 dni).
        SqlProfiler.Start(TimeSpan.FromMilliseconds(200), new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(Path.Combine(logDir, "sql-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} {Message:lj}{NewLine}")
            .CreateLogger());

        try
        {
            return Run(version);
        }
        finally
        {
            SqlProfiler.Stop();   // podsumowanie zapytań SQL sesji
            Log.Information("PZL-EV stop.");
            Log.CloseAndFlush();
        }
    }

    private static int Run(string version)
    {
        AppServices? services = null;
        ShellForm window;
        try
        {
            // Konfiguracja (pzl-ev.json) → usługi wspólne → moduły (Shell/ModuleCatalog.cs) → powłoka.
            var config = AppConfigLoader.Load(AppContext.BaseDirectory);
            Log.Information("Środowisko {Environment}, baza {Database}, korzeń {NetworkRoot}", config.Environment, config.Sql.Describe, config.NetworkRoot);
            services = AppServices.Create(config, version);
            OfferMigrations(services.Sql);
            if (SqlMigrations.AppVersionRefusal(version, SqlMigrations.RequiredAppVersion(services.Sql)) is { } refusal)
            {
                Log.Error("Wersja aplikacji niezgodna z bazą: {Refusal}", refusal);
                Error(refusal, $"{Title} – nieaktualna wersja aplikacji");
                return 1;
            }
            var modules = ModuleCatalog.Create(services);
            window = new ShellForm(modules, services);
        }
        catch (SqlException ex)
        {
            Log.Error(ex, "Brak połączenia z bazą");
            Error($"Baza danych {services?.Sql?.Describe}: {ex.Message}", $"{Title} – baza danych niedostępna");
            return 1;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or IOException)
        {
            Log.Error(ex, "Błąd uruchomienia");
            Error(ex.Message, $"{Title} – nie można uruchomić");
            return 1;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Inny błąd przed pokazaniem okna – komunikat zamiast procesu bez okna.
            Log.Error(ex, "Nieoczekiwany błąd uruchomienia");
            Error($"{ex.GetType().Name}: {ex.Message}", $"{Title} – nie można uruchomić");
            return 1;
        }
        Application.Run(window);
        return 0;
    }

    /// <summary>
    /// Brakujące migracje bazy (sql/mssql) – pytanie przy starcie. „Nie” – aplikacja startuje, a migracje można wykonać
    /// później: Diagnostyka → Migracja (wymaga prawa tworzenia tabel w schemacie).
    /// </summary>
    private static void OfferMigrations(SqlDatabase sql)
    {
        var pending = SqlMigrations.Pending(sql);
        Log.Information("Baza {Database}: wersja schematu {Current}, do wykonania {Pending}", sql.Describe, SqlMigrations.CurrentVersion(sql),
            pending.Count == 0 ? "–" : string.Join(", ", pending.Select(s => s.Name)));
        if (pending.Count == 0)
            return;
        var answer = MessageBox.Show(
            $"Baza {sql.Describe}\nMigracje do wykonania:\n{string.Join("\n", pending.Select(s => "  • " + s.Name))}\n\n" +
            "Wykonać teraz? (wymaga prawa tworzenia tabel w schemacie)\n\n" +
            "Nie – aplikacja uruchomi się bez nich; migracje wykonasz później: Diagnostyka → Migracja.",
            $"{Title} – migracje bazy danych", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            Log.Warning("Migracje odłożone przez użytkownika");
            return;
        }
        var applied = SqlMigrations.Apply(sql);
        Log.Information("Wykonane migracje: {Scripts}", string.Join(", ", applied));
        MessageBox.Show($"Wykonano: {string.Join(", ", applied)}", $"{Title} – migracje bazy danych", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void Error(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
}
