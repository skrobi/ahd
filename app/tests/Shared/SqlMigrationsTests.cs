using Dapper;
using PzlEv.Modules.Administration.Data;
using PzlEv.Modules.Import.Data;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Sources;
using PzlEv.Shared.Utils.Config;
using PzlEv.Shared.Utils.Data.Sql;
using PzlEv.Tests.TestSupport;
using Xunit;

namespace PzlEv.Tests.Shared;

/// <summary>Migracje schematu (sql/mssql) i nazwy obiektów z konfiguracji.</summary>
public sealed class SqlMigrationsTests
{
    private static readonly SqlDatabase Prod = new(new SqlSettings("pzltestdb.intl.lmco.com", "PZLTEST", "FINOP", "PZLEV_"), "0.8.0");

    [Fact]
    public void Logical_names_map_to_schema_and_signature()
    {
        Assert.Equal("[FINOP].[PZLEV_META_ImportBatch]", Prod.Table("meta.ImportBatch"));
        Assert.Equal("[FINOP].[PZLEV_DICT_FxRate]", Prod.Table("dict.FxRate"));
        Assert.Contains("Integrated Security=True", Prod.ConnectionString);
        Assert.Contains("Application Name=\"PZL-EV 0.8.0\"", Prod.ConnectionString);
    }

    /// <summary>Aplikacja starsza niż minimalna wersja zapisana w bazie odmawia pracy (docs/architektura.md, rozdz. 3).</summary>
    [Fact]
    public void Older_app_than_required_by_database_is_refused()
    {
        Assert.Null(SqlMigrations.AppVersionRefusal("0.54.0", new Version(0, 54, 0)));
        Assert.Null(SqlMigrations.AppVersionRefusal("0.55.1", new Version(0, 54, 0)));
        Assert.Null(SqlMigrations.AppVersionRefusal("0.10.0", null));   // baza bez tabel PZL-EV
        Assert.Contains("co najmniej 0.54.0, uruchomiona jest wersja 0.53.9", SqlMigrations.AppVersionRefusal("0.53.9", new Version(0, 54, 0)));
        Assert.NotNull(SqlMigrations.AppVersionRefusal("0.9.0", new Version(0, 10, 0)));   // porównanie liczb, nie tekstu
    }

    /// <summary>Wymagana wersja = najwyższa MinAppVersion wykonanych migracji; bieżąca aplikacja (PzlEv.csproj) ją spełnia.</summary>
    [SqlFact]
    public void Required_app_version_is_highest_of_applied_migrations()
    {
        using var database = new TestDatabase();
        var required = SqlMigrations.RequiredAppVersion(database.Sql);

        Assert.NotNull(required);
        using (var connection = database.Sql.Open())
            Assert.Equal(connection.Query<string>($"SELECT MinAppVersion FROM {database.Sql.Table("meta.SchemaVersion")}").Max(v => Version.Parse(v)), required);
        var project = System.Xml.Linq.XDocument.Load(AppProject());
        Assert.Null(SqlMigrations.AppVersionRefusal(project.Descendants("Version").Single().Value, required));
    }

    /// <summary>app/src/PzlEv.csproj względem tego pliku źródłowego (app/tests/Shared).</summary>
    private static string AppProject([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "PzlEv.csproj"));

    [Fact]
    public void Scripts_are_embedded_numbered_and_parameterised()
    {
        var scripts = SqlMigrations.All();
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67], scripts.Select(s => s.Number));
        Assert.Equal([false, true, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, false, true, false, false, false, false, false, false, true, false, true, false, true, false, false, false, false, false, true, false, false, false, false, false, true, false, false, false, false, false, false, true, false, true, false, false, false, false, false, false, false, false, false, false, false, false], scripts.Select(s => s.IsPresets));   // 002, 023, 030, 032, 034, 040, 046, 053, 055 (*_dane_*) – dane startowe
        Assert.Equal(67, SqlMigrations.Required);

        var batches = SqlMigrations.Batches(scripts[0].Text, "FINOP", "PZLEV_").ToList();
        Assert.True(batches.Count > 5);
        Assert.Contains(batches, b => b.Contains("CREATE TABLE [FINOP].[PZLEV_META_Project]"));
        Assert.All(scripts.SelectMany(s => SqlMigrations.Batches(s.Text, "FINOP", "PZLEV_")),
            b => Assert.False(b.Contains("$(Schema)") || b.Contains("$(Prefix)")));
        // Skrypt sam zapisuje swój numer – bez wpisu aplikacja pyta o migrację przy każdym starcie (wykonana jest pomijana tylko po wpisie).
        Assert.All(scripts, s => Assert.Contains($"VALUES ({s.Number}, N'{s.Name}'", s.Text));
    }

    [SqlFact]
    public void Migrations_create_stage_1_tables_and_skip_executed_scripts()
    {
        using var database = new TestDatabase();   // bez danych startowych

        Assert.Equal(["002_dane_startowe.sql", "023_dane_produkcji.sql", "030_dane_narzuty_cas.sql", "032_dane_formuly_narzutow_cas.sql", "034_dane_narzuty_cas.sql", "040_dane_rodzaj_kosztu.sql", "046_dane_kursy_usd.sql", "053_dane_reguly_i_przebiegi.sql", "055_dane_popraw_w_aplikacji.sql"], SqlMigrations.Pending(database.Sql).Select(s => s.Name));
        Assert.Empty(SqlMigrations.Apply(database.Sql, presets: false));
        Assert.Equal(["002_dane_startowe.sql", "023_dane_produkcji.sql", "030_dane_narzuty_cas.sql", "032_dane_formuly_narzutow_cas.sql", "034_dane_narzuty_cas.sql", "040_dane_rodzaj_kosztu.sql", "046_dane_kursy_usd.sql", "053_dane_reguly_i_przebiegi.sql", "055_dane_popraw_w_aplikacji.sql"], SqlMigrations.Apply(database.Sql));   // pozostałe wykonane – pominięte
        Assert.Empty(SqlMigrations.Apply(database.Sql));                              // wszystko wykonane
        Assert.Empty(SqlMigrations.Pending(database.Sql));
        var status = SqlMigrations.Status(database.Sql);
        Assert.All(status, s => Assert.NotNull(s.AppliedAt));
        Assert.Equal(67, SqlMigrations.CurrentVersion(database.Sql));
        using var connection = database.Sql.Open();
        var tables = connection.Query<string>(
            "SELECT t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE s.name = @schema AND LEFT(t.name, LEN(@prefix)) = @prefix",
            new { schema = TestDatabase.Schema, prefix = database.Sql.Settings.TablePrefix }).ToList();
        // 20 z migracji 001 + META_Parser (004) + CAN_MappingReport, DICT_MappingCorrection (005)
        // + CAN_Row, META_SourceFileContent – CAN_Actuals, CAN_MappingReport, STG_RawRow (007) – META_SourceFileContent (008)
        // + DICT_MappingReport (009) + DICT_WbsCategory (019) + DICT_DjkRate, DICT_ProductionParameter (022)
        // – DICT_MappingReport, DICT_MappingCorrection (025) + DICT_ProjectSource (026)
        // + META_Run, META_RunPin, RUN_Balance, RUN_Issue (027) + DICT_ProjectSetting (028)
        // + DICT_CasBurdenGroup, DICT_CasBurdenRate (029) + DICT_CasPool, DICT_CasBurdenFormula (031)
        // – DICT_CasBurdenFormula + DICT_CasFormula (033) + CAN_ActualsBalance (037) + DICT_RunCheck (047) + DICT_RunReconciliation (049)
        // + DICT_RunDefinition, DICT_RunStep, DICT_RunStepElement, META_RunStep (050) + DICT_RunValidation, RUN_BalanceEv
        // – DICT_RunCheck, DICT_RunReconciliation (051) + CAM_Estimate, CAM_EstimateLine, CAM_EstimateEvent (056)
        // + CAM_Notification (057) + RUN_CostAssignment (059) + RUN_Indicators (066) + META_StructureTask (067)
        Assert.Equal(47, tables.Count);
        Assert.DoesNotContain(tables, t => t.EndsWith("DICT_RunCheck") || t.EndsWith("DICT_RunReconciliation"));
        Assert.DoesNotContain(tables, t => t.EndsWith("CAN_Actuals") || t.EndsWith("CAN_MappingReport") || t.EndsWith("STG_RawRow") || t.EndsWith("SourceFileContent"));
        Assert.Contains(database.Sql.Settings.TablePrefix + "META_PerformanceObjective", tables);
        Assert.Contains(database.Sql.Settings.TablePrefix + "DICT_ScheduleBudget", tables);
        Assert.DoesNotContain(tables, t => t.EndsWith("DICT_MappingReport") || t.EndsWith("DICT_MappingCorrection"));

        // 004: parser ACTUALS w bazie (układ pliku z 2026-10); 007: pola mają sloty w CAN_Row
        var parsers = new SqlSourceConfigStore(database.Sql, new TestServices().Clock, new TestUser()).Parsers();
        var actuals = parsers.Single(p => p.Code == "ACTUALS");
        Assert.Equal(("ACTUALS", "Actuals", 26), (actuals.Code, actuals.Table, actuals.Fields.Count));
        Assert.Equal(ActualsLayout.Columns, actuals.Fields.Where(f => f.Column.Length > 0).Select(f => f.Column));
        Assert.Equal(["CostElementDescr", "PartnerCctr", "SourceObjectName"], actuals.Fields.Where(f => f.Column.Length == 0).Select(f => f.Field));
        Assert.Equal(["WbsElement", "FiscalYear", "Period"], actuals.Fields.Where(f => f.Required).Select(f => f.Field));
        Assert.Equal(new ParserField("CostElement", "Cost Element", FieldTypes.Text, 10, 10, Slot: "T03"), actuals.Fields.Single(f => f.Field == "CostElement"));
        Assert.Equal(["T01", "T02", "T03", "T04", "T05", "T06", "N01", "T07", "N02", "T08", "N03", "N04", "T09", "T10", "T11", "T12", "T13", "T14", "T15",
            "I01", "D01", "I02", "T16", "T17", "T18", "T19"], actuals.Fields.Select(f => f.Slot));   // kolejność pól, osobno dla każdego typu
        Assert.Equal("T 19/40 · N 4/20 · I 2/10 · D 1/10", actuals.SlotUsage);
        var definitionColumns = connection.Query<(string Name, bool Nullable)>(   // kolumny, sygnatura i wersja parsera definicji nieużywane
            "SELECT name, is_nullable FROM sys.columns WHERE object_id = OBJECT_ID(@table)", new { table = database.Sql.Table("meta.SourceDefinition") }).ToList();
        Assert.All(["Columns", "Signature", "ParserVersion"], n => Assert.Contains(definitionColumns, c => c.Name == n && c.Nullable));

        // 005: parser MAPOWANIA (raport mapowań z Excela); 009: raport mapowań to słownik – parser usunięty
        Assert.DoesNotContain(parsers, p => p.Code == "MAPOWANIA");

        // 007: CAN_Row – stała tabela ze slotami i indeksem kolumnowym
        var canonical = database.Sql.Table("can.Row");
        var slots = connection.Query<string>("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@canonical) ORDER BY column_id", new { canonical }).ToList();
        Assert.Equal(["FileId", "RowNumber", "ParserId", "ParserVersion", .. CanonicalSlots.All], slots);
        Assert.Equal("CLUSTERED COLUMNSTORE", connection.ExecuteScalar<string>("SELECT type_desc FROM sys.indexes WHERE object_id = OBJECT_ID(@canonical) AND index_id = 1", new { canonical }));
    }

    /// <summary>
    /// Migracja 052: baza z migracją 051 z aplikacji 0.58.0 (tabela reguł z formułami, bez zmian nowej 051) – po migracji tabela reguł
    /// w kształcie reguł SQL, RUN_BalanceEv, RUN_Issue.Details, bez DICT_RunCheck; reguły startowe – migracja 053.
    /// </summary>
    [SqlFact]
    public void Migration_052_repairs_database_with_formula_rules_from_old_051()
    {
        using var database = new TestDatabase();   // bez danych startowych
        string T(string logical) => database.Sql.Table(logical);
        using (var connection = database.Sql.Open())
        {
            // Stan po starej 051: tabela reguł z formułami, bez RUN_BalanceEv i Details, słowniki 047 i 049 zostały; 052 i 053 – niewykonane.
            connection.Execute(
                $"""
                DROP TABLE {T("dict.RunValidation")};
                CREATE TABLE {T("dict.RunValidation")} (Id BIGINT IDENTITY(1,1) PRIMARY KEY, RowId BIGINT NOT NULL, Version INT NOT NULL, Project VARCHAR(20) NULL,
                    Name NVARCHAR(200) NOT NULL, CheckName NVARCHAR(200) NOT NULL, IsActive BIT NOT NULL, Condition NVARCHAR(4000) NOT NULL, Message NVARCHAR(4000) NOT NULL,
                    Level NVARCHAR(10) NOT NULL, RecordedAt DATETIMEOFFSET(7) NOT NULL, RecordedBy NVARCHAR(128) NOT NULL, SupersededAt DATETIMEOFFSET(7) NULL,
                    SupersededBy NVARCHAR(128) NULL);
                """);
            connection.Execute(
                $"""
                INSERT INTO {T("dict.RunValidation")} (RowId, Version, Name, CheckName, IsActive, Condition, Message, Level, RecordedAt, RecordedBy)
                VALUES (1, 1, N'Stara', N'Jakość danych', 1, N'LICZBA() > 0', N'x', N'WARNING', SYSDATETIMEOFFSET(), N'test');
                DROP TABLE {T("run.BalanceEv")};
                ALTER TABLE {T("run.Issue")} DROP COLUMN Details;
                CREATE TABLE {T("dict.RunCheck")} (Id INT NOT NULL);
                DELETE FROM {T("meta.SchemaVersion")} WHERE Version IN (52, 53);
                """);
        }

        Assert.Equal(["052_naprawa_regul_walidacji.sql", "053_dane_reguly_i_przebiegi.sql", "055_dane_popraw_w_aplikacji.sql"],
            SqlMigrations.Apply(database.Sql).Where(n => n.StartsWith("05")));

        using var check = database.Sql.Open();
        Assert.NotNull(check.ExecuteScalar<int?>($"SELECT COL_LENGTH(N'{T("dict.RunValidation")}', N'SqlText')"));
        Assert.Null(check.ExecuteScalar<int?>($"SELECT COL_LENGTH(N'{T("dict.RunValidation")}', N'CheckName')"));
        Assert.NotNull(check.ExecuteScalar<int?>($"SELECT COL_LENGTH(N'{T("run.Issue")}', N'Details')"));
        Assert.NotNull(check.ExecuteScalar<int?>($"SELECT OBJECT_ID(N'{T("run.BalanceEv")}')"));
        Assert.Null(check.ExecuteScalar<int?>($"SELECT OBJECT_ID(N'{T("dict.RunCheck")}')"));
        Assert.Equal(PzlEv.Shared.Models.Pipeline.RunRules.Starters.Select(r => r.Name), new PzlEv.Modules.Runs.Data.SqlRunStore(database.Sql).Rules().Select(r => r.Name));
    }

    [SqlFact]
    public void Server_info_shows_sql_server_version_and_compatibility_level()
    {
        using var database = new TestDatabase();
        Assert.Matches(@"^SQL Server 20\d\d \(1\d\.[\d.]+\) · .+ · poziom zgodności bazy 1\d0$", database.Sql.ServerInfo());   // Diagnostyka
    }

    [SqlFact]
    public void Migration_started_by_two_people_at_once_runs_the_script_once()
    {
        using var database = new TestDatabase();   // bez danych startowych – 002 do wykonania
        var results = new IReadOnlyList<string>[2];

        Parallel.For(0, 2, i => results[i] = SqlMigrations.Apply(database.Sql));   // blokada sp_getapplock

        // Każdy skrypt dokładnie raz (który wątek wykonał który skrypt – zależy od kolejności zdobycia blokady).
        Assert.Equal(["002_dane_startowe.sql", "023_dane_produkcji.sql", "030_dane_narzuty_cas.sql", "032_dane_formuly_narzutow_cas.sql", "034_dane_narzuty_cas.sql", "040_dane_rodzaj_kosztu.sql", "046_dane_kursy_usd.sql", "053_dane_reguly_i_przebiegi.sql", "055_dane_popraw_w_aplikacji.sql"],
            results.SelectMany(r => r).Order(StringComparer.Ordinal));
        using var connection = database.Sql.Open();
        Assert.Equal(2, connection.ExecuteScalar<int>($"SELECT COUNT(*) FROM {database.Sql.Table("meta.SourceDefinition")}"));
    }

    [SqlFact]
    public void Migration_003_removes_files_stored_despite_failed_validation()
    {
        using var database = new TestDatabase();
        var clock = new TestServices().Clock;
        var store = new SqlImportStore(database.Sql);
        var batch = store.BeginBatch(clock.Now, @"PZL\test", "PC-1", "0.11.0");
        long Register(char hash, string name, string canonicalStatus)
        {
            var sha = new string(hash, 64);
            var id = store.StoreFile(new SourceFileRow(0, sha, "RABIT", name, "ACTUALS_PAF", 10, clock.Now, "csv", null, "utf-8", ";",
                ["A"], "sygnatura", 1, batch, clock.Now, @"PZL\test", canonicalStatus, 0, null), null)!.FileId;
            store.RecordSeen(new SourceFileSeenRow(0, batch, "RABIT", name, 10, clock.Now, sha, FileDecisions.Imported, "ACTUALS_PAF", 1, "zapis wersji 0.11"));
            return id;
        }
        var layout = Register('a', "ACTUALS_PAF2_B6_AC1.csv", "brak – sygnatura kolumn niezgodna z definicją");
        var values = Register('b', "ACTUALS_PAF2_B6_AC2.csv", "brak – 3 błędów wartości");
        var rawOnly = Register('c', "FORECAST_PAF.csv", "brak – źródło bez parsera (tylko wiersze surowe)");
        Assert.NotNull(store.LastSettled("RABIT", "ACTUALS_PAF2_B6_AC1.csv"));
        using (var connection = database.Sql.Open())   // baza sprzed migracji 003
            connection.Execute($"DELETE FROM {database.Sql.Table("meta.SchemaVersion")} WHERE Version = 3");

        Assert.Equal(["003_usuniecie_plikow_niezgodnych.sql"], SqlMigrations.Apply(database.Sql, presets: false));

        Assert.Null(store.File(layout));
        Assert.Null(store.File(values));
        Assert.NotNull(store.File(rawOnly));
        Assert.Null(store.LastSettled("RABIT", "ACTUALS_PAF2_B6_AC1.csv"));    // kolejny import pobierze plik ponownie
        Assert.NotNull(store.LastSettled("RABIT", "FORECAST_PAF.csv"));
        Assert.Equal(3, store.Seen(batch).Count);                              // historia decyzji zostaje
        Assert.Contains(new SqlJournal(database.Sql, clock, new TestUser()).Recent(3), e => e.Message ==
            "Migracja 003 – usunięte pliki niezgodne z definicją źródła: 2 (wiersze surowe: 0); kolejny import pobierze je ponownie");   // treść plików usunięta (008)
    }
}
