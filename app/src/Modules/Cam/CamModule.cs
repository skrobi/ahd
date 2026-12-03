using PzlEv.Modules.Cam.Data;
using PzlEv.Modules.Cam.Services;
using PzlEv.Shared.Models;
using PzlEv.Shared.Utils.Data;
using PzlEv.Shared.Utils.Mail;
using PzlEv.Shared.Utils.Ui.Modularity;
using PzlEv.Shared.Utils.Web;

namespace PzlEv.Modules.Cam;

/// <summary>
/// CAM (F11): estymacje WP dla Finansów, postęp estymacji, wyniki EV WP CAM-a – ekran webowy (trasa „cam”, CamApi).
/// Decyzje finansisty – etap przebiegu „Estymacje CAM” (ICamReview).
/// Test – bez uprawnień (wybór CAM-a z listy).
/// </summary>
public sealed class CamModule : IModule
{
    private CamService? _service;

    public string Key => ModuleKeys.Cam;

    public string? NavLabel => "CAM";

    public string Doc => "docs/funkcjonalnosc.md (moduł CAM), tasks/F11.*";

    // Magazyn: baza MS SQL środowiska – CAM_Estimate*, migracja 056; WP i zapis zatwierdzonej estymacji – kontrakt ICamWorkPackages (Projekty).
    // Rejestruje ICamReview – decyzje finansisty w etapie przebiegu „Estymacje CAM” (Przebiegi) i kolory struktury programu (Projekty).
    public void Initialize(AppServices services)
    {
        _service = new CamService(new SqlCamStore(services.Sql), () => services.Contracts.Get<ICamWorkPackages>(), services, new OutlookMailSender());
        services.Contracts.Register<ICamReview>(new CamReviewSource(_service));
    }

    public string? Route => "cam";

    public void RegisterScreen(BridgeRouter router, ModuleContext context) => new CamApi(_service!).Register(router);
}
