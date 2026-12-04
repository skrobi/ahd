using System.Windows.Forms;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Ui;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Ui.Web;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Shell;

/// <summary>
/// Główne okno: jeden WebView2 z powłoką webową (pasek środowiska, menu modułów – app/web/src/shell) i ekranami modułów.
/// Zna moduły wyłącznie przez IModule: menu z NavLabel / NavBadge / Route, metody mostka ekranu modułu – IModule.RegisterScreen
/// przy pierwszej wiadomości ekranu (router modułu zachowuje stan do zamknięcia aplikacji). Rozmiar 1360 × 880 (minimum
/// 1000 × 600) dopasowany do obszaru roboczego ekranu: okno, które się nie mieści (tablet, powiększenie 150–200%), jest
/// maksymalizowane – pasek tytułu z przyciskami zawsze widoczny; dopasowanie powtarza się po zmianie ekranu.
/// </summary>
public sealed class ShellForm : Form
{
    private static readonly System.Drawing.Size Preferred = new(1360, 880);
    private static readonly System.Drawing.Size Minimum = new(1000, 600);

    private readonly Dictionary<string, IModule> _modules;
    private readonly IReadOnlyList<IModule> _menu;
    private readonly AppServices _services;
    private readonly FileUserSettings _settings;
    private readonly WebScreenHost _host;

    public ShellForm(IReadOnlyList<IModule> modules, AppServices services)
    {
        UiThread.Attach(this);
        _services = services;
        _modules = modules.Where(m => m.Route is not null).ToDictionary(m => m.Key, StringComparer.Ordinal);
        _menu = modules.Where(m => m.NavLabel is not null && m.Route is not null).ToList();
        _settings = new FileUserSettings(FileUserSettings.DefaultPath, services.User.Account);

        Text = $"PZL-EV – {services.Config.Environment}";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        _host = new WebScreenHost(CreateRouter, _menu.FirstOrDefault(m => m.Key == ModuleKeys.Dashboard)?.Route ?? _menu.FirstOrDefault()?.Route ?? "", services.Config.Web);
        Controls.Add(_host);

        Load += (_, _) => FitToWorkArea(initial: true);
        Shown += async (_, _) => await _host.StartAsync();
        DpiChanged += (_, _) => FitToWorkArea(initial: false);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        FormClosed += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            _host.CancelAll();
        };
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => BeginInvoke(() => FitToWorkArea(initial: false));

    /// <summary>Router ekranu: powłoka (Shell.GetMenu) albo moduł z ekranem; metody wspólne – każdy ekran.</summary>
    private BridgeRouter? CreateRouter(string screen)
    {
        if (screen != ScreenDispatcher.ShellScreen && !_modules.ContainsKey(screen))
            return null;
        var router = new BridgeRouter(screen);
        CommonBridgeMethods.Register(router, _services, WebViewRuntime.Version() ?? "brak", _settings);
        if (screen == ScreenDispatcher.ShellScreen)
            ShellBridgeMethods.Register(router, BuildMenu);
        else
            _modules[screen].RegisterScreen(router, new ModuleContext(_services));
        Log.ForContext("Module", screen).Information("Ekran {Screen}: metody mostka {Count}", screen, router.Methods.Count);
        return router;
    }

    private ShellMenu BuildMenu() => new(_services.Config.Environment, _services.User.Account, _services.AppVersion, _services.DataDescription,
        _menu.Select(m => new ShellModule(m.Key, m.NavLabel!, m.NavBadge, m.Route!)).ToList());

    private void FitToWorkArea(bool initial)
    {
        var scale = DeviceDpi / 96f;
        var preferred = new System.Drawing.Size((int)(Preferred.Width * scale), (int)(Preferred.Height * scale));
        var work = Screen.FromControl(this).WorkingArea;
        MinimumSize = new System.Drawing.Size(Math.Min((int)(Minimum.Width * scale), work.Width), Math.Min((int)(Minimum.Height * scale), work.Height));
        if (WindowState != FormWindowState.Normal)
            return;
        if (preferred.Width > work.Width || preferred.Height > work.Height)
        {
            // Nie mieści się – pełny obszar roboczy (pasek tytułu zawsze widoczny), rozmiar po przywróceniu – w granicach ekranu.
            Bounds = new System.Drawing.Rectangle(work.Left, work.Top, Math.Min(preferred.Width, work.Width), Math.Min(preferred.Height, work.Height));
            WindowState = FormWindowState.Maximized;
            return;
        }
        if (initial)
        {
            Size = preferred;
            Location = new System.Drawing.Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
            return;
        }
        // Okno przesunięte poza ekran (np. po obrocie) – z powrotem w obszar roboczy, pasek tytułu widoczny.
        Width = Math.Min(Width, work.Width);
        Height = Math.Min(Height, work.Height);
        Left = Math.Clamp(Left, work.Left, Math.Max(work.Left, work.Right - Width));
        Top = Math.Clamp(Top, work.Top, Math.Max(work.Top, work.Bottom - Height));
    }
}
