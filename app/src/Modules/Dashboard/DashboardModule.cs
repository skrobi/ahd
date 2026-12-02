using System.Windows;
using PzlEv.Modules.Dashboard.Data;
using PzlEv.Modules.Dashboard.Services;
using PzlEv.Modules.Dashboard.ViewModels;
using PzlEv.Modules.Dashboard.Views;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Web;

namespace PzlEv.Modules.Dashboard;

/// <summary>
/// Pulpit (F07): tylko dane z bazy środowiska (SqlDashboardData). Ekran webowy (React, trasa „dashboard”);
/// pzl-ev.json WebUi.LegacyScreens = [ "dashboard" ] – dotychczasowy ekran WPF.
/// </summary>
public sealed class DashboardModule : IModule
{
    public string Key => ModuleKeys.Dashboard;

    public string? NavLabel => "Pulpit";

    public string Doc => "docs/funkcjonalnosc.md (F07)";

    public FrameworkElement CreateView(ModuleContext context)
    {
        var data = new SqlDashboardData(context.Services);
        if (context.Services.Config.Web.UsesLegacy(Key))
            return new DashboardView { DataContext = new DashboardViewModel(data, context.Navigator) };
        return WebScreen.Create(context, Key, "dashboard", new DashboardApi(data, context.Services.Clock).Register);
    }
}
