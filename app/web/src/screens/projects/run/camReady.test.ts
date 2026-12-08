import { describe, expect, it } from 'vitest';
import type { RunCam } from '../../../bridge/contracts/runDetails';
import { camReadiness } from './camReady';

const cam = (c: Partial<RunCam>): RunCam => ({
  cycle: '2026-11', summary: '', editable: true, required: 4, approved: 0, sent: 0, atCam: 0, missing: 0, message: '', items: [], notify: null, ...c,
});

describe('camReadiness', () => {
  it('Uruchomienie ETC: komplet – „Sprawdź ponownie”, braki – czekam', () => {
    expect(camReadiness(cam({ sent: 3, approved: 1 }), 'start')).toMatchObject({ tone: 'ok', title: 'CAM-owie wysłali wszystko: 4 z 4' });
    expect(camReadiness(cam({ sent: 2, atCam: 1, missing: 1 }), 'start')).toMatchObject({ tone: 'info', title: 'Czekam na CAM-ów: wysłane 2 z 4' });
  });

  it('Zatwierdzenie ETC: do decyzji, komplet zatwierdzonych, braki bez decyzji', () => {
    expect(camReadiness(cam({ sent: 2, approved: 2 }), 'approve')).toMatchObject({ tone: 'info', title: 'Do Twojej decyzji: 2' });
    expect(camReadiness(cam({ approved: 4 }), 'approve')!.tone).toBe('ok');
    expect(camReadiness(cam({ approved: 3, missing: 1 }), 'approve')!.tone).toBe('warning');
  });

  it('bez etapu albo bez wymaganych – nic', () => {
    expect(camReadiness(cam({}), undefined)).toBeNull();
    expect(camReadiness(cam({ required: 0 }), 'start')).toBeNull();
  });
});
