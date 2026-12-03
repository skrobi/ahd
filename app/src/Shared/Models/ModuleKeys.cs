namespace PzlEv.Shared.Models;

/// <summary>
/// Klucze modułów – jedyny sposób, w jaki moduł wskazuje inny moduł (przejście – trasa modułu w powłoce webowej).
/// Moduły nie odwołują się do swoich typów nawzajem (docs/architektura.md, rozdz. 5.3).
/// </summary>
public static class ModuleKeys
{
    public const string Dashboard = "dashboard";
    public const string Import = "import";
    public const string MasterData = "master-data";
    public const string Projects = "projects";
    public const string Cam = "cam";
    public const string Runs = "runs";
    public const string Reconciliation = "reconciliation";
    public const string Progress = "progress";
    public const string Evm = "evm";
    public const string Export = "export";
    public const string Administration = "administration";
    public const string Diagnostics = "diagnostics";
    public const string WebPreview = "web-preview";
}
