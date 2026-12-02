using System.Windows;
using PzlEv.Modules.Import.Models;
using PzlEv.Modules.Import.ViewModels;

namespace PzlEv.Modules.Import.Views;

/// <summary>Okno logowania do SharePoint wywoływane z wątku w tle (metody mostka ekranu webowego) – otwierane w wątku okna.</summary>
public sealed class DispatcherLoginDialog(ISharePointLoginDialog inner) : ISharePointLoginDialog
{
    public bool Login(SharePointLoginRequest request) => Application.Current.Dispatcher.Invoke(() => inner.Login(request));
}
