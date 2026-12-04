import { useMemo, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import type { RunSaveResult, RunStepView, RunTemplatesView } from '../../bridge/contracts/runTemplates';
import { Button, Modal } from '../../ui/components';
import { SaveMessage, useConfigAction } from '../administration/SaveMessage';
import { canMove, gateText, insertStep, kind, move, nextName, stepInput, summary } from './steps';

export type TemplateDraft = {
  isNew: boolean;
  /** Identyfikator zapisanego szablonu (zmiana nazwy – programy zostają przy szablonie); null – nowy. */
  id: number | null;
  code: string;
  projectType: string;
  isActive: boolean;
  description: string;
  steps: RunStepView[];
  programs: string[];
};

const FIXED_TEXT = 'Klocek predefiniowany: korzysta z konfiguracji programu (Źródła danych, Parametry programu) – zawsze na początku przebiegu.';
const ACTUALS_TEXT = 'Klocek systemowy: przebieg czeka na zatwierdzenie danych ACTUALS z komentarzem. Struktura programu pokazuje koszty z ostatniego przebiegu z zatwierdzonymi danymi – nowy import RABIT ani niezatwierdzony przebieg ich nie zmieniają.';
const START_ETC_TEXT = 'Klocek systemowy – uruchomienie cyklu estymacji ETC: na początku etapu e-mail z Outlooka do CAM-ów z zaległymi estymacjami programu w cyklu (lista WP, termin; raz w cyklu, „Wyślij ponownie” w panelu etapu). Potem przebieg czeka, aż CAM-owie wyślą estymacje wszystkich wymaganych WP – „Sprawdź ponownie” albo „Kontynuuj bez brakujących” z komentarzem. Przed „Zatwierdzenie ETC”, z tym samym cyklem.';
const ETC_TEXT = 'Klocek systemowy – zatwierdzenie ETC przez Finanse: na początku etapu (gdy zaznaczone) e-mail z Outlooka finansisty do CAM-ów z zaległymi estymacjami programu w cyklu (brak, szkic, zwrócona) – lista WP, termin, uwagi; raz w cyklu („Wyślij ponownie” w panelu etapu). Potem przebieg czeka: finansista przegląda wymagane WP (z CAM-em, niezakończone), zatwierdza ETC (zapis w „Harmonogram i budżet”), zwraca albo otwiera ponownie estymacje i akceptuje stan z komentarzem, także z brakami (WP bez zatwierdzonej estymacji liczą ETC jak dotąd).';

/**
 * Edytor szablonu przebiegu w oknie (dotąd prawa część ekranu WPF): nazwa (do zmiany – programy wskazują szablon identyfikatorem),
 * typ, aktywność, opis, etapy w kafelkach (klocki „+ …”, przesuwanie bez etapów stałych, usuwanie) i panel zaznaczonego etapu.
 */
export function TemplateEditor({ draft, data, onClose, onDone }: {
  draft: TemplateDraft;
  data: RunTemplatesView;
  onClose: () => void;
  onDone: (result: RunSaveResult) => void;
}) {
  const a = data.actions;
  const [t, setT] = useState(draft);
  const [selected, setSelected] = useState(Math.min(2, draft.steps.length - 1));
  const [confirmClose, setConfirmClose] = useState(false);
  const action = useConfigAction(onDone);
  const dirty = JSON.stringify(t) !== JSON.stringify(draft);
  const set = (patch: Partial<TemplateDraft>) => setT((x) => ({ ...x, ...patch }));
  const setStep = (index: number, patch: Partial<RunStepView>) =>
    setT((x) => ({ ...x, steps: x.steps.map((s, i) => (i === index ? { ...s, ...patch } : s)) }));
  const add = (step: RunStepView) => {
    const named = { ...step, name: nextName(step.name, t.steps.map((s) => s.name)) };
    const r = insertStep(t.steps, named, a);
    set({ steps: r.steps });
    setSelected(r.index);
  };
  const remove = (index: number) => {
    const steps = t.steps.filter((_, i) => i !== index);
    set({ steps });
    if (selected === index) setSelected(steps.length - 1);
    else if (selected > index) setSelected(selected - 1);
  };
  const shift = (index: number, delta: number) => {
    set({ steps: move(t.steps, index, delta) });
    if (selected === index) setSelected(index + delta);
    else if (selected === index + delta) setSelected(index);
  };
  const close = () => (dirty ? setConfirmClose(true) : onClose());
  const save = () =>
    void action.run(() => bridge().call('RunTemplates.Save', {
      template: { code: t.code, projectType: t.projectType, isActive: t.isActive, description: t.description, steps: t.steps.map(stepInput), id: t.id },
      isNew: t.isNew,
    }));
  const step = t.steps[selected];

  return (
    <Modal open wide title={t.isNew ? 'Nowy szablon przebiegu' : `Szablon „${draft.code}”`} onClose={close}
      footer={
        <>
          <Button variant="ghost" onClick={close}>Anuluj</Button>
          <Button variant="primary" busy={action.busy} disabled={!dirty && !t.isNew} onClick={save}>Zapisz szablon</Button>
        </>
      }>
      <div className="adm-dialog runs-editor">
        <div className="adm-grid">
          <label className="adm-field">
            <span>Nazwa</span>
            <input className="ui-input" value={t.code} onChange={(e) => set({ code: e.target.value })}
              title={t.id != null ? `Identyfikator szablonu ${t.id} – programy wskazują szablon identyfikatorem, więc zmiana nazwy ich nie odpina` : 'Nazwa szablonu'} />
          </label>
          <label className="adm-field">
            <span>Domyślny dla typu</span>
            <select className="ui-input" value={t.projectType} onChange={(e) => set({ projectType: e.target.value })}
              title="Program bez wybranego przebiegu dostaje aktywny szablon swojego typu, a bez niego – szablon „Wszystkie”">
              {data.projectTypes.map((p) => <option key={p}>{p}</option>)}
            </select>
          </label>
          <label className="adm-check" title="Tylko aktywny szablon można wybrać w programie i uruchomić">
            <input type="checkbox" checked={t.isActive} onChange={(e) => set({ isActive: e.target.checked })} /> Aktywny
          </label>
        </div>
        <label className="adm-field">
          <span>Opis</span>
          <input className="ui-input" value={t.description} onChange={(e) => set({ description: e.target.value })} />
        </label>
        <p className="muted">
          {t.isNew ? 'Nowy szablon (nieaktywny) – ustaw etapy i reguły, zaznacz Aktywny i zapisz.'
            : t.programs.length ? `Wybrany w programach: ${t.programs.join(', ')}`
            : 'Żaden program nie wybrał tego szablonu (programy bez wyboru – szablon domyślny dla typu).'}
        </p>

        <div className="runs-palette" role="toolbar" aria-label="Dodaj etap">
          {data.palette.map((p) => (
            <Button key={p.key} size="sm" title={p.hint} disabled={p.unique && t.steps.some((s) => s.action === p.step.action)} onClick={() => add(p.step)}>
              + {p.label}
            </Button>
          ))}
        </div>

        <ol className="runs-tiles" aria-label="Etapy szablonu">
          {t.steps.map((s, i) => (
            <li key={i} className={`runs-tile${i === selected ? ' is-selected' : ''}${s.fixed ? ' is-fixed' : ''}`}>
              <button type="button" className="runs-tile__body" aria-pressed={i === selected} onClick={() => setSelected(i)}>
                <strong>{i + 1}. {s.name || '(bez nazwy)'}</strong>
                <span className="runs-tile__action">{s.action}</span>
                <span className="runs-tile__gate">{gateText(s, a)}</span>
                <span className="muted">{summary(s, a)}</span>
              </button>
              <span className="runs-tile__tools">
                {s.fixed ? (
                  <span title="Klocek predefiniowany – konfiguracja programu">🔒</span>
                ) : (
                  <>
                    <button type="button" title="Wcześniej" aria-label={`Przesuń ${s.name} wcześniej`} disabled={!canMove(t.steps, i, -1)} onClick={() => shift(i, -1)}>◀</button>
                    <button type="button" title="Później" aria-label={`Przesuń ${s.name} później`} disabled={!canMove(t.steps, i, 1)} onClick={() => shift(i, 1)}>▶</button>
                    <button type="button" title="Usuń etap" aria-label={`Usuń etap ${s.name}`} onClick={() => remove(i)}>✕</button>
                  </>
                )}
              </span>
            </li>
          ))}
        </ol>

        {step && <StepPanel key={selected} step={step} index={selected} data={data} onChange={(patch) => setStep(selected, patch)} />}
        <SaveMessage result={action.result} />
      </div>
      {confirmClose && (
        <Modal open title="Odrzucić zmiany szablonu?" onClose={() => setConfirmClose(false)}
          footer={
            <>
              <Button variant="ghost" onClick={() => setConfirmClose(false)}>Wróć do edycji</Button>
              <Button variant="danger" onClick={onClose}>Odrzuć zmiany</Button>
            </>
          }>
          <p>Masz niezapisane zmiany szablonu „{t.code}”.</p>
        </Modal>
      )}
    </Modal>
  );
}

/** Panel zaznaczonego etapu: opis klocka, warunek i powiadomienie (ETC), nazwa, bramka, zatwierdzenie, opis i reguły (walidacja). */
function StepPanel({ step, index, data, onChange }: { step: RunStepView; index: number; data: RunTemplatesView; onChange: (patch: Partial<RunStepView>) => void }) {
  const k = kind(step, data.actions);
  const [search, setSearch] = useState('');
  const choices = useMemo(() => {
    const known = data.rules.map((r) => ({
      name: r.name,
      level: (r.isActive ? '' : 'wyłączona · ') + r.level,
      description: r.description,
      tables: r.tables.join(', '),
    }));
    const names = new Set(known.map((r) => r.name.toLowerCase()));
    const unknown = step.rules.filter((r) => !names.has(r.toLowerCase())).map((name) => ({
      name, level: 'nieznana', tables: '',
      description: 'Reguły nie ma w regułach walidacji (usunięta albo zmieniona nazwa) – odznacz, aby usunąć z etapu.',
    }));
    return [...known, ...unknown];
  }, [data.rules, step.rules]);
  const term = search.trim().toLowerCase();
  const shown = choices.filter((c) => !term || c.name.toLowerCase().includes(term) || c.tables.toLowerCase().includes(term));
  const selected = new Set(step.rules.map((r) => r.toLowerCase()));
  const toggle = (name: string, on: boolean) =>
    onChange({ rules: on ? [...step.rules, name] : step.rules.filter((r) => r.toLowerCase() !== name.toLowerCase()) });

  return (
    <section className="runs-step" aria-label="Zaznaczony etap">
      <h3>{index + 1}. {step.name}</h3>
      {k.fixed && <p className="muted">{FIXED_TEXT}</p>}
      {k.actuals && <p className="muted">{ACTUALS_TEXT}</p>}
      {(k.etc || k.startEtc) && (
        <>
          <p className="muted">{k.startEtc ? START_ETC_TEXT : ETC_TEXT}</p>
          <div className="runs-row">
            <label className="adm-field">
              <span>Cykl estymacji (warunek)</span>
              <select className="ui-input" value={step.condition} onChange={(e) => onChange({ condition: e.target.value })}
                title="Każdy przebieg – estymacja i zatwierdzenie co tydzień; przebieg zamykający – co miesiąc (w innym tygodniu etap pominięty)">
                {data.conditions.map((c) => <option key={c}>{c}</option>)}
              </select>
            </label>
            {k.etc && (
              <label className="adm-check" title="Na początku etapu e-mail (Outlook) do CAM-ów z zaległymi estymacjami programu w cyklu – raz w cyklu (przypomnienie, gdy jest „Uruchomienie ETC”)">
                <input type="checkbox" checked={step.notify} onChange={(e) => onChange({ notify: e.target.checked })} /> Powiadom CAM-ów
              </label>
            )}
          </div>
        </>
      )}
      {!k.fixed && (
        <>
          <div className="runs-row">
            <label className="adm-field runs-grow">
              <span>Nazwa etapu</span>
              <input className="ui-input" value={step.name} onChange={(e) => onChange({ name: e.target.value })} />
            </label>
            {k.checks && (
              <>
                <label className="adm-field">
                  <span>WARNING</span>
                  <select className="ui-input" value={step.warningGate} onChange={(e) => onChange({ warningGate: e.target.value })}
                    title="Potwierdzenie – przebieg czeka na potwierdzenie z komentarzem; Informacja – idzie dalej. ERROR zawsze zatrzymuje.">
                    {data.gates.map((g) => <option key={g}>{g}</option>)}
                  </select>
                </label>
                <label className="adm-check">
                  <input type="checkbox" checked={step.approval} onChange={(e) => onChange({ approval: e.target.checked })} /> Zatwierdzenie po etapie
                </label>
              </>
            )}
          </div>
          <label className="adm-field">
            <span>Opis etapu</span>
            <input className="ui-input" value={step.description} onChange={(e) => onChange({ description: e.target.value })} />
          </label>
        </>
      )}
      {k.checks && (
        <>
          <div className="runs-row">
            <p className="muted runs-grow">Zaznacz reguły etapu. ERROR zawsze zatrzymuje przebieg. Treść i poziom reguły zmieniasz na zakładce „Reguły walidacji”.</p>
            <input className="ui-input runs-search" type="search" placeholder="Szukaj reguły: nazwa albo tabela" aria-label="Szukaj reguły etapu"
              value={search} onChange={(e) => setSearch(e.target.value)} />
          </div>
          <ul className="runs-rules" aria-label="Reguły etapu">
            {shown.map((c) => (
              <li key={c.name} title={c.description}>
                <label>
                  <input type="checkbox" checked={selected.has(c.name.toLowerCase())} onChange={(e) => toggle(c.name, e.target.checked)} /> {c.name}
                </label>
                <span className={`runs-level${c.level === 'nieznana' ? ' is-unknown' : ''}`}>{c.level}</span>
                <span className="muted mono">{c.tables}</span>
              </li>
            ))}
            {shown.length === 0 && <li className="muted">Brak reguł dla „{search}”.</li>}
          </ul>
        </>
      )}
    </section>
  );
}
