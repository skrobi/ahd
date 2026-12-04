import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { bridge } from '../../bridge/bridge';
import type { ImportBatch, ImportSeenFile, ImportStoredFile } from '../../bridge/contracts/import';
import { useBridgeQuery } from '../../bridge/hooks';
import { buildHref } from '../../router/match';
import { Alert, Button, CollapseToggle, EmptyState, LoadingIndicator, PageHeader, ProgressBar, StatusBadge, useNotify, type Tone } from '../../ui/components';
import { formatDuration } from '../../ui/format';
import { dayLabel } from '../dashboard/dashboard';
import { batchKind, batchView, Decisions, durationSeconds, fileStage, formatSize, stageView, statusDetail, type FileStage } from './importStatus';
import type { ImportFileRef, ImportSession } from './useImportSession';

/** „dziś 14:05”, „wczoraj 18:35”, „poniedziałek 30.11, 09:10”, „20.11.2026, 09:10”. */
function when(iso: string): string {
  const date = new Date(iso);
  const time = date.toLocaleTimeString('pl-PL', { hour: '2-digit', minute: '2-digit' });
  const day = dayLabel(date, new Date());
  return day === 'Dzisiaj' ? `dziś ${time}` : day === 'Wczoraj' ? `wczoraj ${time}` : `${day}, ${time}`;
}

const isToday = (iso: string) => dayLabel(new Date(iso), new Date()) === 'Dzisiaj';

/**
 * Główny widok importu: kiedy był ostatni import i „Importuj”; w trakcie – postęp pobierania każdego pliku; po imporcie
 * z dzisiaj – co pobrano, czego nie i dlaczego. Pliki spoza maski definicji nie są pokazywane (C#: ImportApi).
 */
export function ImportHome({ session }: { session: ImportSession }) {
  const { busy, lastBatch, check } = session;
  const disabled = busy !== null || session.runningElsewhere !== null;
  // „Sprawdź źródła” po zakończeniu ostatniego importu – pokazujemy, co zostanie pobrane (sprawdzenie w trakcie importu – nie).
  const lastEnd = lastBatch ? Date.parse(lastBatch.finishedAt ?? lastBatch.startedAt) : 0;
  const [dismissedAt, setDismissedAt] = useState<string | null>(null);
  const freshCheck = check && !busy && Date.parse(check.checkedAt) > lastEnd && check.checkedAt !== dismissedAt ? check : null;
  const unavailable = check?.locations.filter((l) => !l.accessible) ?? [];

  return (
    <div className="import-home">
      <PageHeader
        title="Import RABIT"
        subtitle={<LastImportLine batch={lastBatch} />}
        actions={
          <>
            <Button icon="search" onClick={session.checkSources} disabled={disabled} busy={busy === 'sprawdzanie źródeł'} title="Co zostanie pobrane – bez importu">
              Sprawdź źródła
            </Button>
            {busy === 'import' ? (
              <Button variant="danger" icon="stop" onClick={session.cancel}>
                Anuluj import
              </Button>
            ) : (
              <Button variant="primary" icon="download" onClick={session.runImport} disabled={disabled}>
                Importuj
              </Button>
            )}
          </>
        }
      />

      {session.loadError && (
        <Alert tone="error" title="Nie udało się odczytać stanu importu" action={<Button onClick={session.reload}>Ponów</Button>}>
          {session.loadError}
        </Alert>
      )}
      {session.runningElsewhere && (
        <Alert tone="warning" title="Trwa import innej osoby" action={<Button onClick={session.reload}>Sprawdź ponownie</Button>}>
          {session.runningElsewhere} – poczekaj na jego zakończenie.
        </Alert>
      )}
      {session.failure && <Alert tone="warning" title="Import nie wykonany">{session.failure}</Alert>}
      {unavailable.map((l) => (
        <Alert key={l.name} tone="error" title={`Lokalizacja „${l.name}” niedostępna – jej pliki nie zostaną pobrane`}>
          {l.status}
        </Alert>
      ))}

      {!session.loaded && <LoadingIndicator label="Wczytywanie…" />}
      {busy === 'sprawdzanie źródeł' && <LoadingIndicator label={session.message || 'Sprawdzanie źródeł…'} />}
      {busy === 'import' && <RunProgress session={session} />}
      {!busy && session.loaded && (freshCheck ? (
        <CheckPreview
          files={freshCheck.files}
          checkedAt={freshCheck.checkedAt}
          onImportFile={disabled ? undefined : (f) => void session.runFile(f)}
          onClose={lastBatch ? () => setDismissedAt(freshCheck.checkedAt) : undefined}
        />
      ) : lastBatch && isToday(lastBatch.startedAt) ? (
        <TodayResult batch={lastBatch} version={session.historyVersion} />
      ) : (
        <div className="ui-card">
          <EmptyState
            icon="download"
            title={lastBatch ? 'Dziś nie było importu' : 'Brak importów w bazie'}
            description={lastBatch ? `Ostatni import #${lastBatch.id}: ${when(lastBatch.startedAt)} (${lastBatch.user}). „Importuj” pobierze nowe i zmienione pliki RABIT.` : '„Importuj” pobierze pliki RABIT pasujące do definicji źródeł.'}
            action={<Button variant="primary" icon="download" onClick={session.runImport} disabled={disabled}>Importuj</Button>}
          />
        </div>
      ))}
      {!busy && session.loaded && <LatestData version={session.historyVersion} disabled={disabled} />}
    </div>
  );
}

/**
 * Ostatnie dane w bazie: najnowsza wersja każdego pliku (kiedy, kto, ile wierszy, stan danych) i „Usuń” – wersja pliku
 * z danymi znika z bazy (odczyty biorą poprzednią wersję), plik wraca przy kolejnym imporcie (C#: ImportService.DeleteFile).
 */
function LatestData({ version, disabled }: { version: number; disabled: boolean }) {
  const files = useBridgeQuery('Import.GetLatestFiles', { count: 20 });
  const { notify, notifyError } = useNotify();
  const [deleting, setDeleting] = useState<number | null>(null);
  const seen = useRef(version);
  useEffect(() => {
    if (seen.current === version) return;
    seen.current = version;
    files.reload();
  }, [version, files]);

  const remove = async (f: ImportStoredFile) => {
    if (!window.confirm(`Usunąć z bazy dane pliku ${f.fileName} (import #${f.batchId}, ${f.rowCount.toLocaleString('pl-PL')} wierszy)?\n\n`
      + 'Raporty i programy wezmą poprzednią wersję tego pliku (jeśli jest). Plik wróci przy kolejnym imporcie.')) return;
    setDeleting(f.id);
    try {
      const result = await bridge().call('Import.DeleteFile', { fileId: f.id });
      notify({ tone: result.deleted ? 'ok' : 'warning', title: result.deleted ? `Usunięto ${f.fileName}` : 'Nie usunięto', message: result.message });
    } catch (error) {
      notifyError('Usunięcie nie powiodło się', error);
    } finally {
      setDeleting(null);
      files.reload();
    }
  };

  if (files.error) return <Alert tone="error" title="Nie udało się odczytać ostatnich danych">{files.error.message}</Alert>;
  if (!files.data) return null;
  return (
    <FileGroup
      title="Ostatnie dane w bazie"
      tone="neutral"
      empty="Brak zaimportowanych danych."
      items={files.data.map((f) => ({
        key: String(f.id),
        name: f.fileName,
        location: f.location,
        reason: `${f.sourceCode} · ${when(f.importedAt)} (${f.importedBy}) · import #${f.batchId} · ${f.rowCount.toLocaleString('pl-PL')} wierszy · dane: ${f.canonicalStatus}`,
        action: (
          <Button size="sm" variant="danger" icon="x" disabled={disabled || deleting !== null} busy={deleting === f.id} onClick={() => void remove(f)}
            title="Usuń tę wersję pliku z danymi z bazy">
            Usuń
          </Button>
        ),
      }))}
    />
  );
}

function LastImportLine({ batch }: { batch: ImportBatch | null }) {
  if (!batch) return <span>Brak importów w bazie.</span>;
  const view = batchView[batchKind(batch.status)];
  return (
    <span className="import-last">
      Ostatni import <strong>{when(batch.startedAt)}</strong>
      <StatusBadge {...view} title={batch.status} />
      <span className="muted">
        #{batch.id} · {batch.user}
        {batch.finishedAt ? ` · ${formatDuration(durationSeconds(batch.startedAt, batch.finishedAt))}` : ''}
      </span>
      <a href={buildHref(`/import/history/${batch.id}`)}>Szczegóły</a>
    </span>
  );
}

/** Krok pliku 0–4 z statusu („3/4 odczyt…” → 3; decyzja → 4). */
function step(status: string | undefined): number {
  if (!status) return 0;
  const match = /^([1-4])\/4/.exec(status);
  return match ? Number(match[1]) : 4;
}

const stepNames = ['pobieranie', 'sprawdzenie', 'zapis do bazy', 'koniec'];

/** Postęp importu: ogółem n / m plików i każdy plik z krokiem 1–4 (pobieranie, sprawdzenie, zapis, decyzja). */
function RunProgress({ session }: { session: ImportSession }) {
  const [, tick] = useState(0);
  useEffect(() => {
    const timer = setInterval(() => tick((t) => t + 1), 1000);
    return () => clearInterval(timer);
  }, []);
  const elapsed = session.startedAt ? (Date.now() - Date.parse(session.startedAt)) / 1000 : null;

  const files = useMemo(() => {
    const rows = (session.check?.files ?? [])
      .filter((f) => (session.forced ? f.location === session.forced.location && f.fileName === session.forced.fileName : fileStage(f.note) === 'toImport'))
      .map((f) => ({ location: f.location, fileName: f.fileName, size: f.size, status: session.live.get(`${f.location}/${f.fileName}`)?.status }));
    for (const f of session.live.values())
      if (!rows.some((r) => r.location === f.location && r.fileName === f.fileName) && fileStage(f.status) !== 'skipped')
        rows.push({ location: f.location, fileName: f.fileName, size: 0, status: f.status });
    const rank = (s?: string) => (!s ? 1 : fileStage(s) === 'running' ? 0 : 2);
    return rows.sort((a, b) => rank(a.status) - rank(b.status));
  }, [session.check, session.live, session.forced]);

  const { done, total } = session.progress;
  return (
    <section className="ui-card import-run" aria-live="polite">
      <div className="import-run__head">
        <StatusBadge tone="running" label="Import w toku" />
        <strong>{session.batchId ? `Import #${session.batchId}` : 'Przygotowanie'}</strong>
        <span className="muted">{elapsed !== null ? formatDuration(elapsed) : ''}</span>
        <span className="ui-grow" />
        {total > 0 && (
          <span className="import-run__count">
            <strong>{done}</strong> / {total} plików
          </span>
        )}
      </div>
      <ProgressBar label="Postęp importu" value={total > 0 ? done / total : undefined} />
      <div className="import-run__message">{session.message || 'Trwa…'}</div>
      {files.length > 0 && (
        <ul className="import-progress">
          {files.map((f) => {
            const s = step(f.status);
            const stage: FileStage | null = f.status ? fileStage(f.status) : null;
            const tone: Tone = stage && stage !== 'running' ? stageView[stage].tone : 'running';
            return (
              <li key={`${f.location}/${f.fileName}`} className={`import-progress__row${!f.status ? ' is-waiting' : ''}`}>
                <div className="import-progress__file">
                  <span className="import-file__name">{f.fileName}</span>
                  <span className="muted">
                    {f.location}
                    {f.size ? ` · ${formatSize(f.size)}` : ''}
                  </span>
                </div>
                <div className="import-steps" role="img" aria-label={f.status ? `Krok ${s} z 4` : 'Czeka'} title={stepNames.join(' → ')}>
                  {[1, 2, 3, 4].map((n) => (
                    <span key={n} className={`import-steps__seg${n < s || (n === s && stage !== 'running') ? ` is-done tone-${tone}` : n === s ? ' is-active' : ''}`} />
                  ))}
                </div>
                <div className="import-progress__status">
                  {!f.status ? (
                    <span className="muted">czeka</span>
                  ) : stage === 'running' ? (
                    <span>{f.status}</span>
                  ) : (
                    <>
                      <StatusBadge {...stageView[stage!]} /> <span className="muted">{statusDetail(f.status)}</span>
                    </>
                  )}
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}

/** Po „Sprawdź źródła”: co zostanie pobrane, a co nie (bez zmian od ostatniego importu). */
function CheckPreview({ files, checkedAt, onClose, onImportFile }: {
  files: { location: string; fileName: string; size: number; note: string }[];
  checkedAt: string;
  onClose?: () => void;
  /** „Pobierz” przy pliku – wymuszony import tylko tego pliku (także bez zmian); undefined – przycisk wyłączony. */
  onImportFile?: (file: ImportFileRef) => void;
}) {
  const action = (f: ImportFileRef, unchanged: boolean) => (
    <Button
      size="sm"
      icon="download"
      disabled={!onImportFile}
      onClick={() => onImportFile?.({ location: f.location, fileName: f.fileName })}
      title={unchanged ? 'Pobierz ten plik ponownie mimo braku zmian (np. po imporcie z błędem)' : 'Pobierz tylko ten plik'}
    >
      Pobierz
    </Button>
  );
  const toImport = files.filter((f) => fileStage(f.note) === 'toImport');
  const unchanged = files.filter((f) => fileStage(f.note) !== 'toImport');
  return (
    <div className="ui-stack">
      <div className="ui-row">
        <span className="muted">Sprawdzono {when(checkedAt)} – nic nie zostało jeszcze pobrane.</span>
        {onClose && (
          <Button size="sm" variant="ghost" icon="back" onClick={onClose}>
            Wynik ostatniego importu
          </Button>
        )}
      </div>
      <FileGroup title="Zostaną pobrane" tone="info" items={toImport.map((f) => ({ key: `${f.location}/${f.fileName}`, name: f.fileName, location: f.location, reason: formatSize(f.size), action: action(f, false) }))} empty="Brak nowych ani zmienionych plików." />
      <FileGroup
        title="Nie zostaną pobrane – bez zmian"
        tone="neutral"
        collapsedByDefault
        items={unchanged.map((f) => ({ key: `${f.location}/${f.fileName}`, name: f.fileName, location: f.location, reason: statusDetail(f.note), action: action(f, true) }))}
      />
    </div>
  );
}

/** Wynik dzisiejszego importu: błędy, pobrane, niepobrane z powodem; problemy spoza plików (np. lokalizacja). */
function TodayResult({ batch, version }: { batch: ImportBatch; version: number }) {
  const details = useBridgeQuery('Import.GetBatchDetails', { batchId: batch.id });
  const seen = useRef(version);
  useEffect(() => {
    if (seen.current === version) return;
    seen.current = version;
    details.reload();
  }, [version, details]);

  if (details.error) return <Alert tone="error" title="Nie udało się odczytać wyniku importu">{details.error.message}</Alert>;
  if (!details.data) return <LoadingIndicator label="Wczytywanie wyniku importu…" />;

  const files = details.data.files;
  const item = (f: ImportSeenFile) => ({ key: String(f.id), name: f.fileName, location: f.location, reason: f.description });
  const errors = files.filter((f) => f.decision === Decisions.error);
  const imported = files.filter((f) => f.decision === Decisions.imported);
  // Wycofane – zapisane, potem usunięte razem z niekompletnym zestawem źródła (błąd innego pliku tego źródła).
  const withdrawn = files.filter((f) => f.decision === Decisions.withdrawn);
  const notDownloaded = files.filter((f) => f.decision === Decisions.skipped || f.decision === Decisions.duplicate);
  // Problemy, których nie widać przy plikach (np. niedostępna lokalizacja, pliki w podfolderach).
  const other = details.data.problems.filter((p) => !errors.some((f) => p.message.includes(f.fileName)));

  return (
    <div className="ui-stack">
      <div className="import-summary">
        <SummaryTile value={imported.length} label="pobrane" tone="ok" />
        <SummaryTile value={errors.length} label="nie pobrane – błąd" tone="error" />
        {withdrawn.length > 0 && <SummaryTile value={withdrawn.length} label="wycofane – zestaw niekompletny" tone="warning" />}
        <SummaryTile value={notDownloaded.length} label="nie pobrane – bez zmian" tone="neutral" />
      </div>
      {other.map((p, i) => (
        <Alert key={i} tone={p.level === 'error' ? 'error' : 'warning'} title={p.element ? `${p.element}` : 'Problem importu'}>
          {p.message}
        </Alert>
      ))}
      {errors.length > 0 && <FileGroup title="Nie pobrano – błąd" tone="error" items={errors.map(item)} />}
      {withdrawn.length > 0 && (
        <FileGroup title="Wycofano – zestaw plików źródła niekompletny (wrócą przy kolejnym imporcie)" tone="warning" items={withdrawn.map(item)} />
      )}
      <FileGroup title="Pobrano" tone="ok" items={imported.map(item)} empty="Żaden plik nie został pobrany." />
      {notDownloaded.length > 0 && (
        <FileGroup
          title="Nie pobrano – bez zmian od poprzedniego importu"
          tone="neutral"
          collapsedByDefault
          items={notDownloaded.map((f) => ({ ...item(f), reason: f.decision === Decisions.duplicate ? `duplikat – ${f.description}` : f.description }))}
        />
      )}
    </div>
  );
}

function SummaryTile({ value, label, tone }: { value: number; label: string; tone: Tone }) {
  return (
    <div className={`ui-card import-summary__tile${value > 0 ? ` tone-${tone}` : ''}`}>
      <span className="import-summary__value">{value}</span>
      <span className="muted">{label}</span>
    </div>
  );
}

type GroupItem = { key: string; name: string; location: string; reason: string; action?: ReactNode };

/** Grupa plików z liczbą; powód przy każdym pliku. Długie grupy (bez zmian) – zwinięte. */
function FileGroup({ title, tone, items, empty, collapsedByDefault = false }: { title: string; tone: Tone; items: GroupItem[]; empty?: string; collapsedByDefault?: boolean }) {
  const [collapsed, setCollapsed] = useState(collapsedByDefault);
  const id = `group-${title.replace(/\W+/g, '-')}`;
  return (
    <section className={`ui-card import-group import-group--${tone}`}>
      <header className="import-group__head">
        <CollapseToggle collapsed={collapsed} onToggle={() => setCollapsed(!collapsed)} label={title} controls={id} />
        <h2>{title}</h2>
        <StatusBadge tone={tone} label={String(items.length)} />
      </header>
      {!collapsed && (
        <ul className="import-group__list" id={id}>
          {items.length === 0 && <li className="muted import-group__empty">{empty ?? 'Brak.'}</li>}
          {items.map((i) => (
            <li key={i.key} className="import-group__row">
              <div className="import-progress__file">
                <span className="import-file__name">{i.name}</span>
                <span className="muted">{i.location}</span>
              </div>
              <div className="import-group__reason">{i.reason}</div>
              {i.action && <div className="import-group__action">{i.action}</div>}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
