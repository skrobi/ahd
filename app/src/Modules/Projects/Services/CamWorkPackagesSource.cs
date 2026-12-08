using PzlEv.Modules.Projects.Models;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Dictionaries;
using Serilog;

namespace PzlEv.Modules.Projects.Services;

/// <summary>
/// Kontrakt ICamWorkPackages (moduł CAM): CAM-owie z „WP i CAM” programów, WP CAM-a ze struktury każdego programu
/// (ProjectService.StructureOf – wiersz własnego WP, najwyżej w drzewie) i zapis zatwierdzonej estymacji (ApplyCamEstimate).
/// WP CAM-a z kosztami – z sesji struktury programu (sessions – te same sesje co ekran programu, StructureApi.Session: koszty ACTUALS
/// i produkcja PZLPROD czytane raz, nie przy każdym wyborze CAM-a); bez sesji – StructureOf przy każdym odczycie.
/// </summary>
public sealed class CamWorkPackagesSource(ProjectService service, Func<string, StructureSession>? sessions = null) : ICamWorkPackages
{
    private static readonly ILogger Logger = Log.ForContext("Module", "projects");

    public IReadOnlyList<CamPerson> Cams()
    {
        var names = service.PersonLookups().GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.OrdinalIgnoreCase);
        var emails = service.PersonEmails();
        return service.Projects()
            .SelectMany(p => service.Rows(ProjectDictionaries.WpCam, p.Code))
            .SelectMany(r => new[] { r["CAM"] }.Concat(ProjectDictionaries.KindCamColumns.Select(c => r[c]))).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(c => new CamPerson(c, names.GetValueOrDefault(c) ?? c, emails.GetValueOrDefault(c)))
            .OrderBy(c => c.Name, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>Najwyżej tyle struktur programów naraz (PZLPROD i baza środowiska – osobne połączenia).</summary>
    public const int Parallelism = 3;

    /// <summary>
    /// Części WP, w których CAM estymuje choć jeden rodzaj kosztu albo jest CAM-em głównym; refresh – koszty i produkcja programów od nowa
    /// (inaczej – z sesji struktury programu, jeśli była już wczytana).
    /// </summary>
    public IReadOnlyList<CamWorkPackage> WorkPackages(string cam, bool refresh = false) =>
        Collect(_ => true, value => string.Equals(value, cam, StringComparison.OrdinalIgnoreCase), costs: true, refresh);

    // Lista wymaganych WP (etap przebiegu, postęp estymacji) – bez kosztów ACTUALS (ACWP, waluta), które są najdroższą częścią struktury.
    public IReadOnlyList<CamWorkPackage> ProjectWorkPackages(string? project) =>
        Collect(code => project is null || string.Equals(code, project, StringComparison.OrdinalIgnoreCase), value => !string.IsNullOrWhiteSpace(value), costs: false);

    /// <summary>
    /// WP z CAM-em spełniającym isCam w programach spełniających inProject: struktura każdego programu raz, programy równolegle
    /// (Parallelism), kolejność programów jak na liście; czas każdego programu w dzienniku aplikacji (log).
    /// </summary>
    private List<CamWorkPackage> Collect(Func<string, bool> inProject, Func<string?, bool> isCam, bool costs, bool refresh = false)
    {
        bool IsCam(string? value) => isCam(value);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var projects = service.Projects().Where(p => inProject(p.Code) && service.Rows(ProjectDictionaries.WpCam, p.Code)
            .Any(r => IsCam(r["CAM"]) || ProjectDictionaries.KindCamColumns.Any(c => IsCam(r[c])))).ToList();
        if (projects.Count == 0)
            return [];
        var mapping = service.Mapping();
        var departmentRates = service.DepartmentRates();
        var fxRates = service.FxRates();
        var perProject = new List<CamWorkPackage>[projects.Count];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            Parallel.For(0, projects.Count, new ParallelOptions { MaxDegreeOfParallelism = Parallelism }, i =>
            {
                var started = watch.ElapsedMilliseconds;
                perProject[i] = Of(projects[i]);
                Logger.Information("CAM: struktura programu {Code} ({Costs}) – {Ms} ms", projects[i].Code, costs ? "z kosztami" : "bez kosztów",
                    watch.ElapsedMilliseconds - started);
            });
        }
        catch (AggregateException ex) when (ex.InnerExceptions.Count > 0)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerExceptions[0]).Throw();
            throw;
        }
        Logger.Information("CAM: {Count} programów – {Ms} ms", projects.Count, watch.ElapsedMilliseconds);
        return [.. perProject.SelectMany(p => p)];

        List<CamWorkPackage> Of(ProjectInfo project)
        {
            var (structure, rates, note) = costs && sessions is not null
                ? sessions(project.Code).Current(refresh)
                : service.StructureOf(project.Code, mapping, departmentRates, fxRates, today, costs);
            var weekly = RunDefinitions.CamWeekly(service.RunDefinitionOf(project.Code));
            // WP z kilkoma CAM-ami rodzajów kosztu – część na każdego CAM-a (CamParts.Split); CAM główny – także daty.
            return structure.Rows.Where(r => r.Wp is not null).GroupBy(r => r.Wp!, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(r => r.Depth).First())
                .SelectMany(row => CamParts.Split(row.Cam, row.CamHours, row.CamMaterials, row.CamOther, row.CamMaterialOverhead).Where(p => IsCam(p.Cam)).Select(part => (row, part)))
                .Select(x => new CamWorkPackage(project.Code, project.Name, x.row.Wp!, x.row.Name, x.part.Cam, x.row.Mpk, rates.Currency,
                    x.row.Start, x.row.Finish, x.row.ForecastStart, x.row.ForecastFinish, x.row.BacHours, x.row.BacMaterial, x.row.Bac, x.row.PvCost, x.row.EvCost,
                    x.row.Acwp, x.row.AcwpLabor, x.row.AcwpMaterial, x.row.AcHours ?? (x.row.ActualDlh != 0 ? x.row.ActualDlh : null),
                    x.row.OpsBacHours is not null, x.row.ProductionEtcHours, x.row.EtcHours, x.row.MaterialEtc, x.row.EtcCost,
                    x.row.UndeliveredByYear ?? new Dictionary<int, decimal>(), ProjectService.HourRates(departmentRates, x.row.Mpk, rates),
                    rates.LaborFactor is { } labor && labor != 0 ? 1 / labor : null,
                    rates.MaterialFactor is { } usd && usd != 0 ? 1 / usd : null, note, x.row.ProductionEtcByYear, x.row.PlanStart, x.row.PlanFinish,
                    x.row.Status == "zakończony", weekly, x.row.ActualStart, x.row.ActualFinish, x.part.Kinds, x.part.Main, x.row.OtherEtc,
                    x.row.MaterialOverheadEtc, x.row.AcwpMaterialOverhead))
                .ToList();
        }
    }

    public string? ApplyEstimate(string project, string wp, decimal? etcHours, decimal? materialEtc, string? currency, DateOnly? forecastStart,
        DateOnly? forecastFinish, DateOnly? actualStart = null, DateOnly? actualFinish = null, decimal? otherEtc = null, decimal? materialOverheadEtc = null) =>
        service.ApplyCamEstimate(project, wp, etcHours, materialEtc, currency, forecastStart, forecastFinish, actualStart, actualFinish, otherEtc, materialOverheadEtc);
}
