using System.Windows.Forms;
using Microsoft.Win32;
using PzlEv.Modules.Import.Models;
using PzlEv.Modules.Import.Services;
using PzlEv.Shared.Utils.Ui;
using Serilog;

namespace PzlEv.Modules.Import.Views;

/// <summary>
/// Okno logowania do SharePoint za bramą F5 – jak okno logowania Office (MS-OFBA). Kontrolka WebBrowser używa
/// silnika przeglądarki Windows (WinINet), który dzieli trwałe ciasteczka z usługą WebClient (WebDAV): po
/// zalogowaniu import czyta lokalizację bez eksportu do Excela. Okno zamyka się samo po osiągnięciu adresu powrotu.
/// </summary>
public sealed class SharePointLoginForm : Form
{
    private static readonly ILogger Logger = Log.ForContext("Module", "import");

    private readonly SharePointLoginRequest _request;
    private readonly WebBrowser _browser;

    public SharePointLoginForm(SharePointLoginRequest request)
    {
        _request = request;
        Text = "Logowanie do SharePoint";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        var scale = DeviceDpi / 96f;
        ClientSize = new System.Drawing.Size((int)(Math.Max(request.Width, 640) * scale), (int)((Math.Max(request.Height, 480) + 60) * scale));

        var info = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
            Text = request.IsOfba
                ? "Zaloguj się do SharePoint (brama F5) – okno zamknie się samo po zalogowaniu."
                : "Zaloguj się do SharePoint (brama F5). Gdy zobaczysz stronę biblioteki, okno zamknie się samo (albo kliknij „Gotowe”).",
        };
        var done = new Button { Text = "Gotowe", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Anuluj", AutoSize = true, DialogResult = DialogResult.Cancel };
        new ToolTip().SetToolTip(done, "Zamknij okno jako zalogowane (gdy strona SharePoint jest już widoczna)");
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        buttons.Controls.AddRange([done, cancel]);
        var top = new Panel { Dock = DockStyle.Top, Height = (int)(44 * scale), Padding = new Padding(12, 6, 12, 6) };
        top.Controls.Add(info);
        top.Controls.Add(buttons);
        CancelButton = cancel;

        _browser = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
        _browser.Navigated += OnNavigated;
        Controls.Add(_browser);
        Controls.Add(top);
        Load += (_, _) => _browser.Navigate(request.LoginUrl);
    }

    private void OnNavigated(object? sender, WebBrowserNavigatedEventArgs e)
    {
        Logger.Information("Logowanie SharePoint: {Url}", e.Url?.GetLeftPart(UriPartial.Path));
        if (e.Url is not null && _request.IsDone(e.Url) && Visible)
            DialogResult = DialogResult.OK;
    }

    /// <summary>
    /// Kontrolka WebBrowser domyślnie działa w trybie IE7 – strona logowania bramy wymaga trybu IE11
    /// (FEATURE_BROWSER_EMULATION dla PZL-EV.exe, ustawienie użytkownika).
    /// </summary>
    internal static void UseModernBrowserMode()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION");
            key.SetValue(Path.GetFileName(Environment.ProcessPath ?? "PZL-EV.exe"), 11001, RegistryValueKind.DWord);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Logger.Warning(ex, "Nie ustawiono trybu przeglądarki IE11 dla okna logowania");
        }
    }
}

/// <summary>Okno logowania do SharePoint – otwierane w wątku okna aplikacji (wywołanie także z metod mostka w tle).</summary>
public sealed class SharePointLoginDialog : ISharePointLoginDialog
{
    public bool Login(SharePointLoginRequest request) => UiThread.Invoke(() =>
    {
        SharePointLoginForm.UseModernBrowserMode();
        using var form = new SharePointLoginForm(request);
        return form.ShowDialog(UiThread.Owner) == DialogResult.OK;
    });
}
