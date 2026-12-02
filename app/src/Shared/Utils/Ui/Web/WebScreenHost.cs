using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using PzlEv.Shared.Utils.Config;
using PzlEv.Shared.Utils.Web;
using Serilog;

namespace PzlEv.Shared.Utils.Ui.Web;

/// <summary>
/// Ekran webowy modułu (React w WebView2) w powłoce WPF – docs/architektura.md, rozdz. 5.4. Wysokość = widoczny obszar
/// strony (przewija się sam ekran webowy). Bezpieczeństwo: wyłącznie zasoby z exe (https://pzl-ev.example/) albo lokalny
/// serwer programisty; inne adresy i nowe okna blokowane; brak obiektów hosta w JavaScript – tylko mostek z białą listą
/// metod (BridgeRouter); wiadomości z innego źródła odrzucane. Błąd (brak WebView2 Runtime, brak zasobów, awaria
/// procesu) – komunikat w miejscu ekranu z „Spróbuj ponownie”; pozostałe ekrany aplikacji działają dalej.
/// </summary>
public sealed class WebScreenHost : Grid
{
    public const string AppOrigin = "https://pzl-ev.example";

    // Polityka treści: skrypty i style tylko z zasobów aplikacji; bez połączeń sieciowych z ekranu (dane – przez mostek).
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; " +
        "connect-src 'none'; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'";

    private static readonly Lazy<WebAssets> Assets = new(() => new WebAssets(Assembly.GetExecutingAssembly()));

    private readonly BridgeRouter _router;
    private readonly string _route;
    private readonly WebUiSettings _settings;
    private readonly ILogger _log;
    private readonly Border _error;
    private readonly TextBlock _errorText;
    private WebView2? _webView;
    private string _origin = AppOrigin;

    public WebScreenHost(BridgeRouter router, string route, WebUiSettings settings)
    {
        _router = router;
        _route = route;
        _settings = settings;
        _log = Log.ForContext("Module", router.Screen);

        // Wysokość = widoczny obszar strony (ScrollViewer PageHost w powłoce) – jak ekran Przebiegi.
        SetBinding(HeightProperty, new Binding(nameof(ScrollViewer.ViewportHeight))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ScrollViewer), 1),
        });

        _errorText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        var retry = new Button { Content = "Spróbuj ponownie", HorizontalAlignment = HorizontalAlignment.Left };
        retry.SetResourceReference(StyleProperty, "Btn");
        retry.Click += async (_, _) => await StartAsync();
        var title = new TextBlock { Text = "Ekran nie mógł zostać wyświetlony", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        _error = new Border
        {
            Visibility = Visibility.Collapsed,
            Padding = new Thickness(20),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel { Children = { title, _errorText, retry } },
        };
        _error.SetResourceReference(Border.BackgroundProperty, "CritSoft");
        Children.Add(_error);

        Loaded += async (_, _) =>
        {
            if (_webView is null)
                await StartAsync();
            else
                _router.Publish("Screen.Activated", new { screen = _router.Screen });
        };
    }

    /// <summary>
    /// Ekran znów widoczny bez ponownego załadowania (np. moduł przełącza strony WPF / webową) – zdarzenie Screen.Activated,
    /// jak po powrocie z menu.
    /// </summary>
    public void NotifyActivated()
    {
        if (_webView is not null)
            _router.Publish("Screen.Activated", new { screen = _router.Screen });
    }

    private async Task StartAsync()
    {
        _error.Visibility = Visibility.Collapsed;
        if (_webView is not null)
        {
            Children.Remove(_webView);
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
            var webView = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0xEE, 0xF2, 0xF3) };
            Children.Insert(0, webView);
            _webView = webView;
            await webView.EnsureCoreWebView2Async(environment);
            Configure(webView.CoreWebView2, environment);

            _origin = _settings.DevServerUrl is { } dev ? new Uri(dev).GetLeftPart(UriPartial.Authority) : AppOrigin;
            var url = $"{_origin}/index.html#/{_route}";
            _log.Information("Ekran webowy {Screen}: {Url}, WebView2 {Version}", _router.Screen, url, version);
            webView.CoreWebView2.Navigate(url);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowError($"Nie udało się uruchomić WebView2: {ex.Message}", ex);
        }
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
            _log.Warning("Ekran webowy {Screen}: zablokowano przejście do {Uri}", _router.Screen, e.Uri);
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            _log.Warning("Ekran webowy {Screen}: zablokowano nowe okno {Uri}", _router.Screen, e.Uri);
        };
        core.NavigationCompleted += (_, e) =>
        {
            // OperationCanceled – przejście zablokowane przez NavigationStarting (ekran zostaje).
            if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                ShowError($"Ekran się nie załadował ({e.WebErrorStatus}).", null);
        };
        core.ProcessFailed += (_, e) =>
        {
            _router.CancelAll();
            ShowError($"Proces przeglądarki ekranu zakończył się błędem ({e.ProcessFailedKind}). Dane nie zostały utracone – spróbuj ponownie.", null);
        };

        _router.Send = message => Dispatcher.InvokeAsync(() => _webView?.CoreWebView2?.PostWebMessageAsString(message));
        core.WebMessageReceived += async (_, e) =>
        {
            if (!IsOwnOrigin(e.Source))
            {
                _log.Warning("Ekran webowy {Screen}: odrzucono wiadomość ze źródła {Source}", _router.Screen, e.Source);
                return;
            }
            string message;
            try
            {
                message = e.TryGetWebMessageAsString();
            }
            catch (ArgumentException)
            {
                _log.Warning("Ekran webowy {Screen}: wiadomość mostka nie jest tekstem", _router.Screen);
                return;
            }
            var response = await _router.HandleAsync(message);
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
            _log.Warning("Ekran webowy {Screen}: brak zasobu {Path}", _router.Screen, path);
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
            _log.Error("Ekran webowy {Screen}: {Message}", _router.Screen, message);
        else
            _log.Error(ex, "Ekran webowy {Screen}: {Message}", _router.Screen, message);
        _errorText.Text = message;
        _error.Visibility = Visibility.Visible;
        if (_webView is not null)
            _webView.Visibility = Visibility.Collapsed;
    }
}
