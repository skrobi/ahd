using System.Windows;
using PzlEv.Modules.Import.Data;
using PzlEv.Modules.Import.Services;
using PzlEv.Modules.Import.ViewModels;
using PzlEv.Modules.Import.Views;
using PzlEv.Shared.Models;
using PzlEv.Shared.Models.Pipeline;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Web;

namespace PzlEv.Modules.Import;

/// <summary>
/// Import źródeł (F05, G1): lokalizacje RABIT i folder Do_importu → wersje plików i dane kanoniczne. Ekran webowy
/// (React, trasa „import”); pzl-ev.json WebUi.LegacyScreens = [ "import" ] – dotychczasowy ekran WPF.
/// </summary>
public sealed class ImportModule : IModule
{
    public string Key => ModuleKeys.Import;

    public string? NavLabel => "Import RABIT";

    public string Doc => "docs/pipeline-fazy.md (G1), docs/zrodla-danych.md";

    public IReadOnlyList<StageDescriptor> Stages { get; } =
    [
        new("G1", "Import źródeł", "Faza globalna", StageScope.Global, CanAutoRun: true),
    ];

    /// <summary>Kontrakt ISourceImport dla innych modułów (import źródeł projektu).</summary>
    public void Initialize(AppServices services) =>
        services.Contracts.Register<ISourceImport>(new SourceImport(new ImportService(new SqlImportStore(services.Sql), services), new SharePointLoginDialog()));

    public FrameworkElement CreateView(ModuleContext context)
    {
        var store = new SqlImportStore(context.Services.Sql);
        var service = new ImportService(store, context.Services);
        if (context.Services.Config.Web.UsesLegacy(Key))
            return new ImportView { DataContext = new ImportViewModel(service, store, new SharePointLoginDialog()) };
        var login = new DispatcherLoginDialog(new SharePointLoginDialog());
        var api = new ImportApi(service, store, context.Services.Problems, context.Services.Clock, progress => SharePointSignIn.Run(service, login, progress));
        return WebScreen.Create(context, Key, "import", api.Register);
    }
}
