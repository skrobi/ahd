using System.Reflection;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using PzlEv.Shared.Utils.Config;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Shared.Utils.Ui.Web;

/// <summary>
/// Ekrany webowe (React w WebView2) w oknie aplikacji – docs/architektura.md, rozdz. 5.4. Jeden WebView2 dla całej aplikacji:
/// powłoka (menu) i ekrany modułów w jednym dokumencie, wiadomości mostka kieruje ScreenDispatcher (klucz modułu w kopercie).
/// Bezpieczeństwo: wyłącznie zasoby z exe (https://pzl-ev.example/) albo lokalny serwer programisty; inne adresy i nowe okna
/// blokowane; brak obiektów hosta w JavaScript – tylko mostek z białą listą metod każdego modułu; wiadomości z innego źródła
/// odrzucane. Błąd (brak WebView2 Runtime, brak zasobów, awaria procesu) – komunikat w oknie z „Spróbuj ponownie”.
/// </summary>
public sealed class WebScreenHost : UserControl
{
    public const string AppOrigin = "https://pzl-ev.example";

    // Polityka treści: skrypty i style tylko z zasobów aplikacji; bez połączeń sieciowych z ekranu (dane – przez mostek).
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; " +
        "connect-src 'none'; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'";

    private static readonly Lazy<WebAssets> Assets = new(() => new WebAssets(Assembly.GetExecutingAssembly()));

    private readonly ScreenDispatcher _dispatcher;
    private readonly string _route;
    private readonly WebUiSettings _settings;
    private readonly ILogger _log = Log.ForContext("Module", "shell");
    private readonly Panel _error;
    private readonly Label _errorText;
    private WebView2? _webView;
    private string _origin = AppOrigin;

    /// <param name="createRouter">Router ekranu (klucz modułu albo ScreenDispatcher.ShellScreen); null – nieznany ekran.</param>
    /// <param name="route">Trasa otwierana na starcie, np. "dashboard".</param>
    public WebScreenHost(Func<string, BridgeRouter?> createRouter, string route, WebUiSettings settings)
    {
        _dispatcher = new ScreenDispatcher(createRouter, Post);
        _route = route;
        _settings = settings;
        Dock = DockStyle.Fill;
        BackColor = System.Drawing.Color.FromArgb(0xEE, 0xF2, 0xF3);

        var title = new Label { Text = "Ekran nie mógł zostać wyświetlony", AutoSize = true, Font = new System.Drawing.Font(Font.FontFamily, 12f, System.Drawing.FontStyle.Bold), Margin = new Padding(0, 0, 0, 8) };
        _errorText = new Label { AutoSize = true, MaximumSize = new System.Drawing.Size(900, 0), Margin = new Padding(0, 0, 0, 12) };
        var retry = new Button { Text = "Spróbuj ponownie", AutoSize = true };
        retry.Click += async (_, _) => await StartAsync();
        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(20), WrapContents = false };
        layout.Controls.AddRange([title, _errorText, retry]);
        _error = new Panel { Dock = DockStyle.Fill, Visible = false, BackColor = System.Drawing.Color.FromArgb(0xFB, 0xEA, 0xEA) };
        _error.Controls.Add(layout);
        Controls.Add(_error);
    }

    /// <summary>Uruchomienie ekranu (po pokazaniu okna).</summary>
    public Task StartAsync() => Start();

    private async Task Start()
    {
        _error.Visible = false;
        if (_webView is not null)
        {
            Controls.Remove(_webView);
            _webView.Dispose();
            _webView = null;
        }

        var version = WebViewRuntime.Version();
        if (version is null)
        {
            ShowError("Brak składnika Microsoft Edge WebView2 Runtime na tym komputerze. W Windows 10/11 instaluje go Windows Update; " +
                      "jeśli jest zablokowany polityką IT – poproś dział IT o instalację „WebView2 Runtime (Evergreen)”.", null);
            return;
        }
        if (_settings.DevServerUrl is null && !Assets.Value.Available)
        {
            ShowError("Brak zasobów ekranów webowych w PZL-EV.exe (aplikacja zbudowana bez app\\web\\dist). Zbuduj aplikację przez build.cmd.", null);
            return;
        }

        try
        {
            var environment = await WebViewRuntime.Environment();
            var webView = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = System.Drawing.Color.FromArgb(0xEE, 0xF2, 0xF3) };
            Controls.Add(webView);
            webView.BringToFront();
            _webView = webView;
            await webView.EnsureCoreWebView2Async(environment);
            Configure(webView.CoreWebView2, environment);

            _origin = _settings.DevServerUrl is { } dev ? new Uri(dev).GetLeftPart(UriPartial.Authority) : AppOrigin;
            var url = $"{_origin}/index.html#/{_route}";
            _log.Information("Okno aplikacji: {Url}, WebView2 {Version}", url, version);
            webView.CoreWebView2.Navigate(url);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowError($"Nie udało się uruchomić WebView2: {ex.Message}", ex);
        }
    }

    /// <summary>Anuluje trwające wywołania mostka (zamknięcie okna).</summary>
    public void CancelAll() => _dispatcher.CancelAll();

    /// <summary>Wiadomość do ekranu (zdarzenie mostka) – z dowolnego wątku.</summary>
    private void Post(string message)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        BeginInvoke(() => _webView?.CoreWebView2?.PostWebMessageAsString(message));
    }

    private void Configure(CoreWebView2 core, CoreWebView2Environment environment)
    {
        var settings = core.Settings;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = true;
        settings.AreDevToolsEnabled = _settings.DevTools;
        settings.AreDefaultContextMenusEnabled = _settings.DevTools;
        settings.AreBrowserAcceleratorKeysEnabled = _settings.DevTools;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = true;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;

        if (_settings.DevServerUrl is null)
        {
            core.AddWebResourceRequestedFilter($"{AppOrigin}/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => e.Response = Serve(environment, e.Request.Uri);
        }

        core.NavigationStarting += (_, e) =>
        {
            if (IsOwnOrigin(e.Uri))
                return;
            e.Cancel = true;
            _log.Warning("Okno aplikacji: zablokowano przejście do {Uri}", e.Uri);
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            _log.Warning("Okno aplikacji: zablokowano nowe okno {Uri}", e.Uri);
        };
        core.NavigationCompleted += (_, e) =>
        {
            // OperationCanceled – przejście zablokowane przez NavigationStarting (ekran zostaje).
            if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                ShowError($"Ekran się nie załadował ({e.WebErrorStatus}).", null);
        };
        core.ProcessFailed += (_, e) =>
        {
            _dispatcher.CancelAll();
            ShowError($"Proces przeglądarki zakończył się błędem ({e.ProcessFailedKind}). Dane nie zostały utracone – spróbuj ponownie.", null);
        };

        core.WebMessageReceived += async (_, e) =>
        {
            if (!IsOwnOrigin(e.Source))
            {
                _log.Warning("Okno aplikacji: odrzucono wiadomość ze źródła {Source}", e.Source);
                return;
            }
            string message;
            try
            {
                message = e.TryGetWebMessageAsString();
            }
            catch (ArgumentException)
            {
                _log.Warning("Okno aplikacji: wiadomość mostka nie jest tekstem");
                return;
            }
            var response = await _dispatcher.HandleAsync(message);
            if (response is not null)
                _webView?.CoreWebView2?.PostWebMessageAsString(response);
        };
    }

    private CoreWebView2WebResourceResponse Serve(CoreWebView2Environment environment, string uri)
    {
        var path = new Uri(uri).AbsolutePath;
        var stream = Assets.Value.Open(path, out var contentType);
        if (stream is null)
        {
            _log.Warning("Okno aplikacji: brak zasobu {Path}", path);
            return environment.CreateWebResourceResponse(null, 404, "Not Found", "Content-Type: text/plain");
        }
        // Zasoby z exe – kopia w pamięci (strumień zasobu nie może być czytany przez WebView2 z innego wątku).
        var memory = new MemoryStream();
        using (stream)
            stream.CopyTo(memory);
        memory.Position = 0;
        var headers = $"Content-Type: {contentType}\nContent-Security-Policy: {ContentSecurityPolicy}\nX-Content-Type-Options: nosniff\nCache-Control: no-cache";
        return environment.CreateWebResourceResponse(memory, 200, "OK", headers);
    }

    private bool IsOwnOrigin(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && string.Equals(parsed.GetLeftPart(UriPartial.Authority), _origin, StringComparison.OrdinalIgnoreCase);

    private void ShowError(string message, Exception? ex)
    {
        if (ex is null)
            _log.Error("Okno aplikacji: {Message}", message);
        else
            _log.Error(ex, "Okno aplikacji: {Message}", message);
        _errorText.Text = message;
        _error.Visible = true;
        _error.BringToFront();
        if (_webView is not null)
            _webView.Visible = false;
    }
}
