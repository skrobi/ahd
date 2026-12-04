using System.Globalization;
using PzlEv.Modules.Administration.Models;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Db;
using PzlEv.Shared.Models.Sources;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Modules.Administration.Services;

/// <summary>
/// Metody mostka ekranu webowego Administracja (F08; docs/zrodla-danych.md, rozdz. 2–3) –
/// Admin.Get (definicje, lokalizacje, parsery), Admin.DefinitionHistory, Admin.SaveDefinition,
/// Admin.DeleteDefinition, Admin.SaveLocation, Admin.DeleteLocation, Admin.ParserHistory, Admin.SaveParser, Admin.DeleteParser, Admin.ColumnsFromFile (okno pliku otwiera C#;
/// ekran dostaje tylko pola i przykłady). Walidacja, konflikty wersji i dziennik – SourceConfigService.
/// </summary>
public sealed class AdministrationApi(SourceConfigService service, Func<string, string?>? openFile = null)
{
    private static readonly ILogger Logger = Log.ForContext("Module", ModuleKeys.Administration);

    public void Register(BridgeRouter router)
    {
        RegisterDefinitionEditor(router);
        router.Register<AdminIdRequest, IReadOnlyList<SourceDefinitionRow>>("Admin.DefinitionHistory", (r, ct) =>
            Task.Run(() => (IReadOnlyList<SourceDefinitionRow>)service.DefinitionHistory(r.Id).Reverse().ToList(), ct));
        router.Register<AdminDeleteDefinitionRequest, ConfigSaveResult>("Admin.DeleteDefinition", (r, ct) =>
            Task.Run(() => service.DeleteDefinition(r.DefinitionId, r.Version), ct));
        router.Register<AdminDeleteRequest, ConfigSaveResult>("Admin.DeleteParser", (r, ct) => Task.Run(() => service.DeleteParser(r.Id, r.Version), ct));
        router.Register<AdminDeleteRequest, ConfigSaveResult>("Admin.DeleteLocation", (r, ct) => Task.Run(() => service.DeleteLocation(r.Id, r.Version), ct));
        router.Register<LocationInput, ConfigSaveResult>("Admin.SaveLocation", (r, ct) =>
            Task.Run(() => service.SaveLocation(r with { Name = r.Name ?? "", Path = r.Path ?? "" }), ct));
        router.Register<AdminIdRequest, IReadOnlyList<ParserRow>>("Admin.ParserHistory", (r, ct) =>
            Task.Run(() => (IReadOnlyList<ParserRow>)service.ParserHistory(r.Id).Reverse().ToList(), ct));
        router.Register<AdminParserRequest, ConfigSaveResult>("Admin.SaveParser", (r, ct) => Task.Run(() => service.SaveParser(Parser(r)), ct));
        router.Register<AdminColumnsRequest, AdminColumnsResult>("Admin.ColumnsFromFile", (r, ct) => Task.Run(() => ColumnsFromFile(r), ct));
    }

    /// <summary>Okno nowej definicji źródła (Admin.Get – parsery i definicje, Admin.SaveDefinition) – także ekran programu (ISourceDefinitionEditor).</summary>
    public void RegisterDefinitionEditor(BridgeRouter router)
    {
        router.Register("Admin.Get", ct => Task.Run(() => Get(), ct));
        router.Register<DefinitionInput, ConfigSaveResult>("Admin.SaveDefinition", (r, ct) => Task.Run(() => service.SaveDefinition(Clean(r)), ct));
    }

    public AdminView Get() => new(service.Definitions(), service.Locations(), service.Parsers(),
        FieldTypes.All.Select(t => new AdminOption(t, FieldTypes.Label(t))).ToList(), FieldTypes.DefaultTextLength);

    public AdminColumnsResult ColumnsFromFile(AdminColumnsRequest r)
    {
        var fields = (r.Fields ?? []).Select(Field).ToList();
        if (openFile is null)
            throw new BridgeException("Unavailable", "Okno wyboru pliku niedostępne.");
        var path = openFile("Przykładowy plik źródła – kolumny z wiersza nagłówków");
        if (path is null)
            return new AdminColumnsResult(false, "Anulowano – nic nie wczytano.", []);
        try
        {
            var columns = SourceConfigService.ColumnsFromFile(fields, SourceConfigService.ReadSample(path), Path.GetFileName(path));
            return new AdminColumnsResult(true, columns.Message, columns.Fields.Select((f, i) => View(f, columns.Samples[i])).ToList());
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Warning(ex, "Kolumny z pliku {Path}: błąd odczytu", path);
            return new AdminColumnsResult(false, $"Nie udało się odczytać pliku {Path.GetFileName(path)}: {ex.Message}", []);
        }
    }

    private static DefinitionInput Clean(DefinitionInput r) =>
        r with { Code = r.Code ?? "", Prefix = r.Prefix ?? "", ReportType = r.ReportType ?? "", Parser = r.Parser ?? SourceParsers.None };

    private static ParserInput Parser(AdminParserRequest r) =>
        new(r.ParserId, r.Version, r.Code ?? "", r.Name ?? "", (r.Fields ?? []).Select(Field).ToList(), r.Active);

    /// <summary>Pole z ekranu: pusta długość – null, nie-liczba – -1 (błąd walidacji).</summary>
    public static ParserField Field(ParserFieldInput f)
    {
        var column = f.Column ?? "";
        return new ParserField(f.Field ?? "", column, f.Type ?? FieldTypes.Text, Number(f.Length), Number(f.PadDigits),
            f.Required && column.Trim().Length > 0, string.IsNullOrEmpty(f.Slot) ? null : f.Slot);
    }

    private static ParserFieldView View(ParserField f, string sample) => new(f.Field, f.Column, f.Type,
        f.Length?.ToString(CultureInfo.InvariantCulture) ?? "", f.PadDigits?.ToString(CultureInfo.InvariantCulture) ?? "", f.Required, f.Slot ?? "", sample);

    private static int? Number(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : -1;
}
