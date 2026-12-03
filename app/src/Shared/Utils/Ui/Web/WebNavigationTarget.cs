using PzlEv.Shared.Utils.Ui.Modularity;

namespace PzlEv.Shared.Utils.Ui.Web;

/// <summary>
/// Przejście z parametrem (INavigator.NavigateTo(moduł, parametr)) do ekranu webowego: DataContext hosta ekranu, przekazuje
/// parametr modułowi (np. słownik z filtrem – DictionaryApi.Open).
/// </summary>
public sealed class WebNavigationTarget(Action<object> navigated) : INavigationTarget
{
    public void NavigatedTo(object parameter) => navigated(parameter);
}
