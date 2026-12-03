using System.Windows.Input;
using PzlEv.Modules.Diagnostics.Models;
using PzlEv.Modules.Diagnostics.Services;
using PzlEv.Shared.Models.PzlProd;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Ui.Mvvm;

namespace PzlEv.Modules.Diagnostics.ViewModels;

/// <summary>
/// Diagnostyka środowiska (ekran WPF – WebUi.LegacyScreens = [ "diagnostics" ]) – wynik testu stosu, migracje bazy i sprawdzenie
/// PZLPROD; logika wspólna z ekranem webowym – EnvironmentDiagnostics.
/// </summary>
public sealed class DiagnosticsViewModel : ObservableObject
{
    private readonly EnvironmentDiagnostics _diagnostics;
    private IReadOnlyList<MigrationInfo> _migrations = [];
    private string _migrationStatus = "";
    private bool _migrating;
    private string _pzlProdStatus;
    private IReadOnlyList<PzlProdFlagValue> _pzlProdFlags = [];
    private bool _checkingPzlProd;

    public DiagnosticsViewModel(AppServices services)
    {
        _diagnostics = EnvironmentDiagnostics.From(services);
        var view = _diagnostics.Overview();
        Environment = view.Environment;
        Packages = view.Packages;
        PzlProd = view.PzlProd.Connection;
        _pzlProdStatus = view.PzlProd.Status;
        Show(view.Migrations);
        Migrate = new AsyncRelayCommand(DoMigrate, () => !_migrating);
        CheckPzlProd = new AsyncRelayCommand(DoCheckPzlProd, () => !_checkingPzlProd && view.PzlProd.Available);
    }

    /// <summary>Środowisko: runtime, system, ścieżka, konto, wersja, środowisko, dane, foldery, serwer SQL.</summary>
    public IReadOnlyList<DiagnosticsInfo> Environment { get; }

    public IReadOnlyList<PackageInfo> Packages { get; }

    public IReadOnlyList<MigrationInfo> Migrations { get => _migrations; private set => SetProperty(ref _migrations, value); }

    public string MigrationStatus { get => _migrationStatus; private set => SetProperty(ref _migrationStatus, value); }

    public ICommand Migrate { get; }

    public string PzlProd { get; }

    public string PzlProdStatus { get => _pzlProdStatus; private set => SetProperty(ref _pzlProdStatus, value); }

    public IReadOnlyList<PzlProdFlagValue> PzlProdFlags { get => _pzlProdFlags; private set => SetProperty(ref _pzlProdFlags, value); }

    public ICommand CheckPzlProd { get; }

    private void Show(DiagnosticsMigrations migrations)
    {
        Migrations = migrations.Scripts;
        MigrationStatus = migrations.Status;
    }

    private async Task DoMigrate()
    {
        _migrating = true;
        MigrationStatus = "Migracja w toku…";
        try
        {
            if (await Task.Run(() => _diagnostics.Migrate()) is { } result)
                Show(result);
        }
        finally
        {
            _migrating = false;
        }
    }

    private async Task DoCheckPzlProd()
    {
        _checkingPzlProd = true;
        PzlProdStatus = "Sprawdzanie PZLPROD…";
        try
        {
            var check = await Task.Run(() => _diagnostics.CheckPzlProd());
            PzlProdFlags = check.Flags;
            PzlProdStatus = check.Status;
        }
        finally
        {
            _checkingPzlProd = false;
        }
    }
}
