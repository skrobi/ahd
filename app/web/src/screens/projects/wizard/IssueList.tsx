import type { ObjectivesIssue } from '../../../bridge/contracts/objectives';
import { Icon } from '../../../ui/icons';

const LABEL = { error: 'BŁĄD', warning: 'UWAGA', ok: 'OK' } as const;

/** Lista kontroli kreatora (ERROR / WARNING / PASS) – jak listy problemów kreatora WPF. */
export function IssueList({ issues, empty }: { issues: ObjectivesIssue[]; empty?: string }) {
  if (issues.length === 0) return empty ? <p className="muted wz-note">{empty}</p> : null;
  return (
    <ul className="wz-issues">
      {issues.map((i, n) => (
        <li key={n} className={`is-${i.level}`}>
          <Icon name={i.level === 'ok' ? 'check' : i.level === 'error' ? 'alert' : 'info'} />
          <span className="wz-issues__level">{LABEL[i.level]}</span>
          {i.element && <span className="mono">{i.element}</span>}
          <span>{i.message}</span>
        </li>
      ))}
    </ul>
  );
}
