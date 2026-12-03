using PzlEv.Modules.Diagnostics.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Data.Sql;
using Serilog;

namespace PzlEv.Modules.Diagnostics.Services;

/// <summary>
/// Diagnostyka środowiska (ekran webowy i WPF): opis środowiska z wynikiem testu stosu (runtime, ścieżka uruchomienia, konto,
/// pakiety), migracje bazy – stan skryptów sql/mssql i „Migracja” (wykonuje brakujące, wykonane pomija; jedna naraz) oraz
/// sprawdzenie PZLPROD (liczba wierszy LOG.WBS i WBS_DIC, wartości znaczników aktywności Z_ACTIVE i LOEKZ).
/// </summary>
public sealed class EnvironmentDiagnostics(
    Func<IReadOnlyList<DiagnosticsInfo>> environment,
    Func<string> serverInfo,
    Func<IReadOnlyList<SqlMigrations.ScriptStatus>> migrations,
    Func<IReadOnlyList<string>> migrate,
    string pzlProdConnection,
    Func<PzlProdCheck>? checkPzlProd)
{
    private static readonly ILogger Logger = Log.ForContext("Module", ModuleKeys.Diagnostics);

    public const string NoPzlProd = "Dodaj sekcję PzlProd w pzl-ev.json (Server, Database, Schema) – bez niej Słowniki i programy nie pokażą struktury P1S.";

    private readonly SemaphoreSlim _migrating = new(1, 1);

    public static EnvironmentDiagnostics From(AppServices services) => new(
        () =>
        [
            new("Runtime", PackageDiagnostics.Runtime),
            new("System", PackageDiagnostics.Os),
            new("Uruchomiono z", PackageDiagnostics.ExePath),
            new("Konto Windows", $@"{System.Environment.UserDomainName}\{System.Environment.UserName}"),
            new("Wersja aplikacji", services.AppVersion),
            new("Środowisko", services.Config.Environment),
            new("Dane", services.DataDescription),
            new("Korzeń folderów", services.Config.NetworkRoot),
            new("Folder Do_importu", services.Config.ImportFolder),
        ],
        services.Sql.ServerInfo,
        () => SqlMigrations.Status(services.Sql),
        () => SqlMigrations.Apply(services.Sql),
        services.Config.PzlProd?.Describe ?? "brak sekcji PzlProd w pzl-ev.json",
        services.PzlProd is { } prod ? () => new SqlPzlProdSource(prod).Check() : null);

    public DiagnosticsOverview Overview()
    {
        var info = environment().ToList();
        string server;
        try
        {
            server = serverInfo();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Odczyt wersji serwera SQL nieudany");
            server = $"nie udało się odczytać: {ex.Message}";
        }
        info.Add(new DiagnosticsInfo("Serwer SQL", server));
        Logger.Information("Runtime: {Runtime}; OS: {Os}; Exe: {Exe}", PackageDiagnostics.Runtime, PackageDiagnostics.Os, PackageDiagnostics.ExePath);
        return new DiagnosticsOverview(info, Packages(), Migrations(null), new DiagnosticsPzlProd(pzlProdConnection, checkPzlProd is not null,
            checkPzlProd is null ? NoPzlProd : "", []));
    }

    /// <summary>Pakiety z założeń wczytane w runtime; brak któregoś w bundlu – wiersz BŁĄD (wynik testu negatywny), bez wywracania aplikacji.</summary>
    public static IReadOnlyList<PackageInfo> Packages()
    {
        try
        {
            var packages = PackageDiagnostics.Collect();
            foreach (var p in packages)
                Logger.Information("Pakiet {Name} {Version} ({Location})", p.Name, p.Version, p.Location);
            return packages;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Nie udało się wczytać pakietów");
            return [new PackageInfo("BŁĄD", ex.GetType().Name, ex.Message)];
        }
    }

    /// <summary>Stan migracji; message – wynik ostatniej migracji zamiast „Do wykonania: n”.</summary>
    public DiagnosticsMigrations Migrations(string? message)
    {
        try
        {
            var status = migrations();
            var scripts = status.Select(s => new MigrationInfo(s.Script.Name,
                s.AppliedAt is { } at ? $"wykonana {at.ToLocalTime():dd.MM.yyyy HH:mm} · {s.AppliedBy}" : "do wykonania", s.AppliedAt is not null)).ToList();
            var pending = status.Count(s => s.AppliedAt is null);
            return new DiagnosticsMigrations(scripts, message ?? (pending == 0 ? "Wszystkie migracje wykonane." : $"Do wykonania: {pending}."), pending);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Odczyt stanu migracji nieudany");
            return new DiagnosticsMigrations([], message ?? $"Nie udało się odczytać stanu migracji: {ex.Message}", 0);
        }
    }

    /// <summary>„Migracja”: brakujące skrypty (błąd – skrypt wycofany); druga migracja w tym samym czasie – null (odmowa).</summary>
    public DiagnosticsMigrations? Migrate()
    {
        if (!_migrating.Wait(0))
            return null;
        try
        {
            var applied = migrate();
            Logger.Information("Migracja z Diagnostyki: {Scripts}", applied.Count == 0 ? "brak do wykonania" : string.Join(", ", applied));
            return Migrations(applied.Count == 0
                ? "Brak migracji do wykonania – wszystkie skrypty są już w bazie."
                : $"Wykonano: {string.Join(", ", applied)}. Uruchom aplikację ponownie, aby wszystkie ekrany pokazały nowe dane.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Migracja nieudana");
            return Migrations($"Migracja nieudana (skrypt wycofany): {ex.Message}");
        }
        finally
        {
            _migrating.Release();
        }
    }

    /// <summary>Sprawdzenie PZLPROD kontem AD (tylko odczyt).</summary>
    public DiagnosticsPzlProd CheckPzlProd()
    {
        if (checkPzlProd is null)
            return new DiagnosticsPzlProd(pzlProdConnection, false, NoPzlProd, []);
        try
        {
            var check = checkPzlProd();
            Logger.Information("PZLPROD: {Elements} elementów, {Groups} grup", check.Elements, check.Groups);
            return new DiagnosticsPzlProd(pzlProdConnection, true, $"LOG.WBS: {check.Elements} elementów, LOG.WBS_DIC: {check.Groups} grup. " +
                "Aplikacja przyjmuje: LOEKZ niepuste = usunięty; Z_ACTIVE puste, 0 albo N = nieaktywny.", check.Flags);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Error(ex, "Sprawdzenie PZLPROD nieudane");
            return new DiagnosticsPzlProd(pzlProdConnection, true, $"PZLPROD niedostępny: {ex.Message}", []);
        }
    }
}
