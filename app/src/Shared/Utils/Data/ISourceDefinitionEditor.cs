namespace PzlEv.Shared.Utils.Data;

/// <summary>
/// Nowa definicja źródła poza ekranem Administracja (ekran programu: Konfiguracja → „Źródła danych”, okno „Uzupełnij parametry” przebiegu):
/// metody mostka Admin.Get i Admin.SaveDefinition modułu Administracja – ta sama walidacja, kontrola wersji i dziennik co ekran
/// Administracja (F08). Rejestruje go moduł Administracja (AppServices.Contracts).
/// </summary>
public interface ISourceDefinitionEditor
{
    void Register(PzlEv.Shared.Utils.Web.BridgeRouter router);
}
