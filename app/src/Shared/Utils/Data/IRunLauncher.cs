using PzlEv.Shared.Models.Db;

namespace PzlEv.Shared.Utils.Data;

/// <summary>
/// Przebiegi projektów w tle – kontrakt modułu Przebiegi dla innych modułów (lista projektów: stan i zakończenie przebiegu;
/// uruchomienie – zakładka Przebieg ekranu projektu: szczegóły – IRunPanels, uruchomienie – metody niżej). Rejestruje go moduł Przebiegi (AppServices.Contracts).
/// Wynik zapisuje się w bazie (meta.RunPin, run.Issue); po zakończeniu – powiadomienie Windows.
/// </summary>
public interface IRunLauncher
{
    /// <summary>Przebieg projektu trwa w tej aplikacji.</summary>
    bool IsRunning(string project);

    /// <summary>Zakończenie przebiegu (projekt; wątek okna).</summary>
    event Action<string>? Finished;

    /// <summary>Ostatnie uruchomienie przebiegu każdego projektu (lista projektów).</summary>
    IReadOnlyDictionary<string, RunPinRow> Latest();

    /// <summary>Ostatnie uruchomienia przebiegów projektu (od najnowszego).</summary>
    IReadOnlyList<RunPinRow> Pins(string project, int count);

    /// <summary>Wyniki kontroli uruchomienia.</summary>
    IReadOnlyList<RunIssueRow> Issues(long pinId);

    /// <summary>Postęp przebiegu w tle (projekt, tekst).</summary>
    event Action<string, string>? Progress;

    /// <summary>Etapy uruchomienia (kolejno).</summary>
    IReadOnlyList<RunStepRow> Steps(long pinId);

    /// <summary>Uruchomienie ma etap do wykonania (dalsze etapy do najbliższej bramki).</summary>
    bool CanContinue(long pinId);

    /// <summary>Etap wymaga potwierdzenia (WARNING przy bramce, zatwierdzenie ręczne) albo akceptacji błędów.</summary>
    bool CanConfirm(long pinId, int stepNo);

    /// <summary>Etap można wykonać ponownie (wcześniejsze zakończone, nic w toku).</summary>
    bool CanRerun(long pinId, int stepNo);

    /// <summary>Nowe uruchomienie przebiegu w tle; wynik – null (ruszył) albo powód odmowy. Wywołanie z wątku okna (logowanie SharePoint).</summary>
    Task<string?> Start(string project);

    /// <summary>Dalsze etapy uruchomienia do najbliższej bramki.</summary>
    Task<string?> Continue(string project, long pinId);

    /// <summary>Potwierdzenie etapu z komentarzem (także akceptacja błędów), potem dalsze etapy.</summary>
    Task<string?> Confirm(string project, long pinId, int stepNo, string comment);

    /// <summary>Ponowne wykonanie etapu, potem dalsze etapy.</summary>
    Task<string?> Rerun(string project, long pinId, int stepNo);

    /// <summary>
    /// Cykl estymacji CAM programu (RRRR-MM albo RRRR-Tnn) zamknięty: najnowsze uruchomienie przebiegu w tym cyklu ma zatwierdzone
    /// „Zamknięcie okresu” (zamrożone) albo przeszło do końca (zakończone) – struktura bez kolorów estymacji.
    /// </summary>
    bool CamCycleClosed(string project, string cycle) => false;

    /// <summary>
    /// Programy, w których przebieg doszedł do etapu „Uruchomienie ETC” albo „Zatwierdzenie ETC”, a cykl nie jest zamknięty → kod cyklu
    /// estymacji (RRRR-MM albo RRRR-Tnn) – tylko ich WP widzi CAM na liście zadań (moduł CAM), w cyklu przebiegu.
    /// </summary>
    IReadOnlyDictionary<string, string> CamOpenCycles() => new Dictionary<string, string>();
}
