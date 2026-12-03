using PzlEv.Modules.Import.Models;

namespace PzlEv.Modules.Import.Services;

/// <summary>Okno logowania do SharePoint (MS-OFBA) – logika importu nie otwiera okien sama (SharePointLoginForm, WinForms).</summary>
public interface ISharePointLoginDialog
{
    /// <summary>true – logowanie zakończone (osiągnięty adres powrotu / strona witryny albo „Gotowe”).</summary>
    bool Login(SharePointLoginRequest request);
}
