using System.Windows;
using System.Windows.Controls;
using PzlEv.Modules.MasterData.ViewModels;
using PzlEv.Shared.Utils.Data;

namespace PzlEv.Modules.MasterData.Views;

/// <summary>
/// „Struktura P1S (PZLPROD)” z ekranu webowego Słowniki – dotychczasowy podgląd drzewa LOG.WBS (P1sStructureView, tylko
/// do odczytu) w osobnym oknie (kontrolka WebView2 przykrywa elementy WPF w swoim obszarze – docs/architektura.md, rozdz. 10).
/// </summary>
public static class P1sStructureWindow
{
    public static void Show(IPzlProdSource? source)
    {
        var model = new P1sStructureViewModel(source);
        var window = new Window
        {
            Title = "Struktura P1S (PZLPROD)",
            Width = 980,
            Height = 820,
            MinWidth = 600,
            MinHeight = 400,
            Owner = Application.Current?.MainWindow,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(16),
                Content = new P1sStructureView { DataContext = model },
            },
        };
        window.SetResourceReference(Control.BackgroundProperty, "Surface");
        window.Loaded += (_, _) => model.EnsureLoaded();
        window.Show();
    }
}
