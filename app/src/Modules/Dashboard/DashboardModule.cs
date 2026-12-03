using PzlEv.Modules.Dashboard.Data;
using PzlEv.Modules.Dashboard.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Dashboard;

/// <summary>
/// Pulpit (F07): tylko dane z bazy środowiska (SqlDashboardData). Ekran webowy (React, trasa „dashboard”).
/// </summary>
public sealed class DashboardModule : IModule
{
    public string Key => ModuleKeys.Dashboard;

    public string? NavLabel => "Pulpit";

    public string Doc => "docs/funkcjonalnosc.md (F07)";

    public string? Route => "dashboard";

    public void RegisterScreen(BridgeRouter router, ModuleContext context) =>
        new DashboardApi(new SqlDashboardData(context.Services), context.Services.Clock).Register(router);
}
