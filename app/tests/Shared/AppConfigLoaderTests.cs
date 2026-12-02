using PzlEv.Shared.Utils.Config;
using Xunit;

namespace PzlEv.Tests.Shared;

public class AppConfigLoaderTests
{
    private static AppConfig LoadJson(string json)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, AppConfigLoader.FileName), json);
        return AppConfigLoader.Load(dir);
    }

    [Fact]
    public void Shipped_configuration_file_is_valid_for_test()
    {
        // app/pzl-ev.json – wzór kopiowany obok exe (z komentarzami).
        var config = AppConfigLoader.Load(AppContext.BaseDirectory);

        Assert.Equal("TEST", config.Environment);
        Assert.Equal(new SqlSettings("pzltestdb.intl.lmco.com", "PZLTEST", "FINOP", "PZLEV_"), config.Sql);
        Assert.Equal(new SqlSettings("splmcd03", "PZLPROD", "LOG", ""), config.PzlProd);   // struktura P1S – tylko odczyt
        if (OperatingSystem.IsWindows())
            Assert.DoesNotContain("%", config.NetworkRoot);   // %LOCALAPPDATA% rozwinięte
        Assert.EndsWith(Path.Combine("00_Global", "RABIT", "Do_importu"), config.ImportFolder);
    }

    [Fact]
    public void Missing_file_is_an_error_with_path_and_template()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;

        var ex = Assert.Throws<InvalidOperationException>(() => AppConfigLoader.Load(dir));

        Assert.Contains(Path.Combine(dir, AppConfigLoader.FileName), ex.Message);
        Assert.Contains(@"app\pzl-ev.json", ex.Message);
    }

    [Fact]
    public void Env_selects_environment_section()
    {
        var config = LoadJson(
            """
            {
              // komentarz dozwolony
              "Env": "prod",
              "Environments": {
                "TEST": { "NetworkRoot": "C:\\test", "Sql": { "Server": "t", "Database": "PZLTEST", "Schema": "FINOP" } },
                "PROD": { "NetworkRoot": "\\\\serwer\\udzial\\PZL-EV", "Sql": { "Server": "prod", "Database": "PZLPROD", "Schema": "EV", "TrustServerCertificate": true } },
              }
            }
            """);

        Assert.Equal("PROD", config.Environment);
        Assert.Equal(@"\\serwer\udzial\PZL-EV", config.NetworkRoot);
        Assert.Equal(new SqlSettings("prod", "PZLPROD", "EV", "PZLEV_", TrustServerCertificate: true), config.Sql);
        Assert.Null(config.PzlProd);   // sekcja PzlProd opcjonalna – ekran Mapowanie pokazuje, czego brakuje
    }

    [Fact]
    public void PzlProd_section_is_read_without_table_prefix()
    {
        var config = LoadJson(
            """
            { "Env": "TEST", "Environments": { "TEST": { "NetworkRoot": "C:\\x", "Sql": { "Server": "s", "Database": "d", "Schema": "FINOP" },
              "PzlProd": { "Server": "splmcd03", "Database": "PZLPROD", "Schema": "LOG" } } } }
            """);

        Assert.Equal(new SqlSettings("splmcd03", "PZLPROD", "LOG", ""), config.PzlProd);
        Assert.Equal("[LOG].[WBS]", new PzlEv.Shared.Utils.Data.Sql.SqlDatabase(config.PzlProd!, "test").Table("WBS"));
    }

    [Theory]
    [InlineData("""{ "Environments": {} }""", "Env")]
    [InlineData("""{ "Env": "PROD", "Environments": { "TEST": {} } }""", "Environments.PROD")]
    [InlineData("""{ "Env": "TEST", "Environments": { "TEST": { "Sql": { "Server": "s", "Database": "d", "Schema": "FINOP" } } } }""", "NetworkRoot")]
    [InlineData("""{ "Env": "TEST", "Environments": { "TEST": { "NetworkRoot": "C:\\x" } } }""", "Sql")]
    [InlineData("""{ "Env": "TEST", "Environments": { "TEST": { "NetworkRoot": "C:\\x", "Sql": { "Server": "s", "Database": "d" } } } }""", "Schema")]
    [InlineData("""{ "Env": "TEST", "Environments": { "TEST": { "NetworkRoot": "C:\\x", "Sql": { "Server": "s", "Database": "d", "Schema": "FINOP]; DROP" } } } }""", "dozwolone litery")]
    [InlineData("""{ "Env": "TEST", """, "niepoprawny JSON")]
    public void Invalid_configuration_is_reported(string json, string message) =>
        Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => LoadJson(json)).Message);

    [Fact]
    public void WebUi_section_is_optional_and_read_from_root()
    {
        const string env = """ "Env": "TEST", "Environments": { "TEST": { "NetworkRoot": "C:\\x", "Sql": { "Server": "s", "Database": "d", "Schema": "FINOP" } } } """;

        var none = LoadJson("{" + env + "}");
        Assert.Null(none.WebUi);
        Assert.False(none.Web.UsesLegacy("import"));
        Assert.Null(none.Web.DevServerUrl);

        var web = LoadJson("{" + env + """, "WebUi": { "LegacyScreens": [ "Import", "" ], "DevServerUrl": "http://localhost:5173", "DevTools": true } }""");
        Assert.True(web.Web.UsesLegacy("import"));   // bez wielkości liter; puste pominięte
        Assert.Equal(["Import"], web.Web.LegacyScreens);
        Assert.Equal("http://localhost:5173", web.Web.DevServerUrl);
        Assert.True(web.Web.DevTools);

        // Wzór pzl-ev.json: ekrany webowe z exe, bez narzędzi programisty.
        var shipped = AppConfigLoader.Load(AppContext.BaseDirectory).Web;
        Assert.Empty(shipped.LegacyScreens);
        Assert.Null(shipped.DevServerUrl);
        Assert.False(shipped.DevTools);
    }

    [Theory]
    [InlineData("https://localhost:5173")]
    [InlineData("http://serwer.firma:5173")]
    [InlineData("localhost:5173")]
    public void WebUi_dev_server_must_be_local_http(string url)
    {
        var json = """{ "Env": "TEST", "Environments": { "TEST": { "NetworkRoot": "C:\\x", "Sql": { "Server": "s", "Database": "d", "Schema": "FINOP" } } }, "WebUi": { "DevServerUrl": "URL" } }""";

        var ex = Assert.Throws<InvalidOperationException>(() => LoadJson(json.Replace("URL", url)));

        Assert.Contains("DevServerUrl", ex.Message);
    }
}
