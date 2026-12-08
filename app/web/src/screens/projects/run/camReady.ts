import type { RunCam } from '../../../bridge/contracts/runDetails';

// Czy Finanse mogą iść dalej: stan estymacji wymaganych WP prostymi słowami – w Uruchomieniu ETC (czy CAM-owie już wszystko wysłali),
// w Zatwierdzeniu ETC (co czeka na decyzję, czy wszystko zatwierdzone). Bez etapu (szczegóły przebiegu) – nic.

export type CamStage = 'start' | 'approve';
export type CamReadiness = { tone: 'ok' | 'info' | 'warning'; title: string; text: string };

export function camReadiness(cam: RunCam, stage: CamStage | undefined): CamReadiness | null {
  if (!stage || cam.required === 0) return null;
  const ready = cam.sent + cam.approved;
  if (stage === 'start') {
    return cam.atCam + cam.missing === 0
      ? {
          tone: 'ok',
          title: `CAM-owie wysłali wszystko: ${ready} z ${cam.required}`,
          text: 'Kliknij „Sprawdź ponownie” – etap się zakończy, a przebieg przejdzie do Zatwierdzenia ETC.',
        }
      : {
          tone: 'info',
          title: `Czekam na CAM-ów: wysłane ${ready} z ${cam.required}`,
          text: `U CAM-a ${cam.atCam}, brak ${cam.missing}. Gdy wyślą, kliknij „Sprawdź ponownie”; możesz też iść dalej bez brakujących (z komentarzem).`,
        };
  }
  if (cam.approved === cam.required)
    return { tone: 'ok', title: `Wszystkie wymagane estymacje zatwierdzone: ${cam.approved} z ${cam.required}`, text: 'Możesz zaakceptować etap z komentarzem.' };
  if (cam.sent > 0)
    return {
      tone: 'info',
      title: `Do Twojej decyzji: ${cam.sent}`,
      text: `Zatwierdzone ${cam.approved} z ${cam.required}. Przy każdej wysłanej: Zatwierdź, Zwróć albo „Szczegóły / popraw”.`,
    };
  return {
    tone: 'warning',
    title: `Zatwierdzone ${cam.approved} z ${cam.required}, nic nie czeka na decyzję`,
    text: `U CAM-a ${cam.atCam}, brak ${cam.missing}. Możesz poczekać albo zaakceptować etap z brakami (komentarz) – te WP zostaną z dotychczasowym ETC.`,
  };
}
