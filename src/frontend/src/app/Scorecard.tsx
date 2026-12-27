import { useEffect, useRef, useState } from 'react';
import { api } from '../shared/api/client';
import type { components } from '../shared/api/schema';
import { Icon } from '../shared/Icon';
import { strings } from '../shared/strings.tr';

type Card = components['schemas']['ScorecardResponse'];

/** Who is signed in, for the shell (spec 0003, R2). */
export interface Identity {
  organizationName: string;
  userName: string;
  role: string;
  /** The organization's current month, computed by the service (spec 0007, R4). */
  year?: number;
  month?: number;
}

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'empty'; card: Card };

const TIMEOUT_MS = 10_000;

/** Only an answer of the agreed shape is a scorecard; anything else is the error (AC-6). */
function isCard(data: unknown): data is Card {
  if (typeof data !== 'object' || data === null) {
    return false;
  }
  const card = data as Record<string, unknown>;
  const month = Number(card.month);
  return (
    typeof card.organizationName === 'string' &&
    typeof card.userName === 'string' &&
    typeof card.role === 'string' &&
    Number.isInteger(Number(card.year)) &&
    Number.isInteger(month) &&
    month >= 1 &&
    month <= 12 &&
    card.isEmpty === true
  );
}

/** The identity alone: true whatever the scorecard holds (review 0005, L-8). */
function isIdentity(data: unknown): data is Identity {
  if (typeof data !== 'object' || data === null) {
    return false;
  }
  const card = data as Record<string, unknown>;
  return (
    typeof card.organizationName === 'string' &&
    typeof card.userName === 'string' &&
    typeof card.role === 'string'
  );
}

/** The raw answer, or undefined for any failure and for no answer in time. */
async function fetchScorecard(signal: AbortSignal): Promise<unknown> {
  // A plain timer, not AbortSignal.timeout: the limit must also stop a request that never answers.
  const late = new AbortController();
  const timer = setTimeout(() => late.abort(), TIMEOUT_MS);
  try {
    const { data } = await api.GET('/api/scorecard', {
      signal: AbortSignal.any([signal, late.signal]),
    });
    return data;
  } catch {
    return undefined;
  } finally {
    clearTimeout(timer);
  }
}

/** Any failure, and no answer in time, is the same error to the user (AC-6). */
async function askScorecard(signal: AbortSignal): Promise<State> {
  const data = await fetchScorecard(signal);
  return isCard(data) ? { kind: 'empty', card: data } : { kind: 'error' };
}

/** Who is signed in, for a page other than the scorecard (spec 0005: the pipeline needs the role). */
export async function askIdentity(signal: AbortSignal): Promise<Identity | null> {
  const data = await fetchScorecard(signal);
  if (!isIdentity(data)) {
    return null;
  }
  const { organizationName, userName, role } = data;
  const { year, month } = data as { year?: unknown; month?: unknown };
  return { organizationName, userName, role, ...periodOf(year, month) };
}

/** The service's month, when it gave one as numbers. */
const periodOf = (year: unknown, month: unknown) =>
  Number.isInteger(Number(year)) &&
  Number.isInteger(Number(month)) &&
  year !== null &&
  month !== null
    ? { year: Number(year), month: Number(month) }
    : {};

export const roleLabel = (role: string) => strings.roles[role] ?? role;

/** The period the service computed, as "Aralık 2026" (R2, R4: never the browser's clock). */
export const periodLabel = (year: number | string, month: number | string) =>
  `${strings.scorecard.months[Number(month) - 1]} ${Number(year)}`;

export function Scorecard({ onIdentity }: { onIdentity?: (identity: Identity) => void }) {
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [attempt, setAttempt] = useState(0);
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    const leaving = new AbortController();
    void askScorecard(leaving.signal).then((next) => {
      if (leaving.signal.aborted) {
        return;
      }
      setState(next);
      if (next.kind === 'empty') {
        const { organizationName, userName, role } = next.card;
        onIdentity?.({ organizationName, userName, role });
      }
    });
    return () => leaving.abort();
  }, [attempt, onIdentity]);

  function retry() {
    setState({ kind: 'loading' });
    setAttempt(attempt + 1);
    // The button is about to disappear; keep the keyboard user on the page.
    heading.current?.focus();
  }

  const text = strings.scorecard;
  const card = state.kind === 'empty' ? state.card : null;
  return (
    <>
      <div className="page-title">
        <h1 ref={heading} tabIndex={-1}>
          {card ? card.organizationName : strings.menu.scorecard}
        </h1>
        {card && <p>{periodLabel(card.year, card.month)}</p>}
      </div>
      {/* One lasting live region: a region that appears together with its text is often not read. */}
      <div role="status" className="status" hidden={state.kind === 'error'}>
        {state.kind === 'loading' && (
          <div className="panel panel-loading">
            <p>{text.loading}</p>
            <div className="bar bar-short" />
            <div className="bar bar-medium" />
            <div className="bar bar-block" />
          </div>
        )}
        {card && (
          <div className="panel panel-empty">
            <Icon size={48} path="M4 20V10M12 20V4M20 20v-7" />
            <h2>{text.empty.title}</h2>
            <p>{text.empty.text}</p>
          </div>
        )}
      </div>
      {state.kind === 'error' && (
        <div role="alert" className="panel panel-error">
          <Icon size={48} path="M12 3l10 18H2zM12 10v5M12 18v.5" />
          <h2>{text.error.title}</h2>
          <p>{text.error.text}</p>
          <button type="button" className="primary" onClick={retry}>
            {text.error.retry}
          </button>
        </div>
      )}
    </>
  );
}
