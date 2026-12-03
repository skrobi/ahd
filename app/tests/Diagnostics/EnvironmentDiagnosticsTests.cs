using System.Text.Json;
using PzlEv.Modules.Diagnostics.Models;
using PzlEv.Modules.Diagnostics.Services;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Shared.Utils.Web;
using Xunit;

namespace PzlEv.Tests.Diagnostics;

/// <summary>Diagnostyka (ekran webowy i WPF): środowisko z serwerem SQL, migracje (jedna naraz), PZLPROD.</summary>
public class EnvironmentDiagnosticsTests
{
    private static readonly SqlMigrations.Script First = new(1, "001_schemat.sql", "");
    private static readonly SqlMigrations.Script Second = new(2, "002_dane_startowe.sql", "");

    private static EnvironmentDiagnostics Create(Func<string>? server = null, Func<IReadOnlyList<string>>? migrate = null, Func<PzlProdCheck>? pzlProd = null,
        bool applied = false) => new(
        () => [new DiagnosticsInfo("Środowisko", "TEST")],
        server ?? (() => "SQL Server 2022"),
        () => [new SqlMigrations.ScriptStatus(First, new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), "PZL\\admin"),
               new SqlMigrations.ScriptStatus(Second, applied ? DateTimeOffset.UnixEpoch : null, null)],
        migrate ?? (() => ["002_dane_startowe.sql"]),
        "PZLPROD @ srv",
        pzlProd);

    [Fact]
    public void Overview_adds_sql_server_row_also_when_it_fails_and_counts_pending_migrations()
    {
        var view = Create(server: () => throw new InvalidOperationException("brak połączenia")).Overview();

        Assert.Equal(["Środowisko", "Serwer SQL"], view.Environment.Select(e => e.Label));
        Assert.Equal("nie udało się odczytać: brak połączenia", view.Environment[1].Value);
        Assert.NotEmpty(view.Packages);
        Assert.Equal(1, view.Migrations.Pending);
        Assert.Equal("Do wykonania: 1.", view.Migrations.Status);
        Assert.Equal([true, false], view.Migrations.Scripts.Select(s => s.Applied));
        Assert.Equal("do wykonania", view.Migrations.Scripts[1].Status);
        Assert.False(view.PzlProd.Available);
        Assert.Equal(EnvironmentDiagnostics.NoPzlProd, view.PzlProd.Status);
    }

    [Fact]
    public void Migrate_reports_applied_scripts_failure_and_nothing_to_do()
    {
        Assert.StartsWith("Wykonano: 002_dane_startowe.sql.", Create().Migrate()!.Status);
        Assert.Equal("Brak migracji do wykonania – wszystkie skrypty są już w bazie.", Create(migrate: () => [], applied: true).Migrate()!.Status);
        Assert.Equal("Migracja nieudana (skrypt wycofany): błąd składni",
            Create(migrate: () => throw new InvalidOperationException("błąd składni")).Migrate()!.Status);
    }

    [Fact]
    public async Task Second_migration_at_the_same_time_is_refused()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var diagnostics = Create(migrate: () =>
        {
            started.Set();
            release.Wait();
            return [];
        });
        var router = new BridgeRouter("diagnostics");
        new DiagnosticsApi(diagnostics).Register(router);

        var first = Task.Run(() => diagnostics.Migrate());
        started.Wait();
        var second = JsonDocument.Parse((await router.HandleAsync("""{"kind":"request","id":"r","method":"Diagnostics.Migrate","params":null}"""))!).RootElement;
        release.Set();

        Assert.Equal("Refused", second.GetProperty("error").GetProperty("code").GetString());
        Assert.NotNull(await first);
    }

    [Fact]
    public async Task PzlProd_check_shows_counts_flags_or_error()
    {
        var ok = Create(pzlProd: () => new PzlProdCheck(120, 7, [new PzlProdFlagValue("Z_ACTIVE", "", 3)])).CheckPzlProd();
        Assert.True(ok.Available);
        Assert.StartsWith("LOG.WBS: 120 elementów, LOG.WBS_DIC: 7 grup.", ok.Status);
        Assert.Equal("(puste)", ok.Flags[0].Display);

        var failed = Create(pzlProd: () => throw new InvalidOperationException("login failed")).CheckPzlProd();
        Assert.Equal("PZLPROD niedostępny: login failed", failed.Status);
        Assert.Empty(failed.Flags);

        Assert.Equal(EnvironmentDiagnostics.NoPzlProd, Create().CheckPzlProd().Status);

        var router = new BridgeRouter("diagnostics");
        new DiagnosticsApi(Create(pzlProd: () => new PzlProdCheck(1, 1, [new PzlProdFlagValue("LOEKZ", "X", 2)]))).Register(router);
        var result = JsonDocument.Parse((await router.HandleAsync("""{"kind":"request","id":"r","method":"Diagnostics.CheckPzlProd","params":null}"""))!)
            .RootElement.GetProperty("result");
        Assert.Equal("X", result.GetProperty("flags")[0].GetProperty("display").GetString());
        Assert.Equal("PZLPROD @ srv", result.GetProperty("connection").GetString());
    }
}
