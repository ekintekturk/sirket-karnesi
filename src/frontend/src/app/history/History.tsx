import { useEffect, useId, useState } from 'react';
import { exactAmount, shortDate } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { periodLabel } from '../Scorecard';
import { type HistoryEntry, type Subject, readHistory } from './historyApi';

const text = strings.history;

type Values = HistoryEntry['values'];

const money = (amount: Values['amount']) => exactAmount(Number(amount ?? 0));

/**
 * AC-9: "2027-02-01T02:30" is already the organization's wall-clock time; it is shown as it is, never
 * through `Date`, which would move it to the browser's zone.
 */
export function entryTime(at: string): string {
  const [day = '', time = ''] = at.split('T');
  return `${shortDate(day)} ${time}`;
}

function template(v: Values): string {
  if (v.template === 'EqualInstallments') {
    return strings.jobs.templateWords.equal(Number(v.installments));
  }
  if (v.template === 'MonthlyRecurring') {
    return strings.jobs.templateWords.monthly(periodLabel(Number(v.endYear), Number(v.endMonth)));
  }
  return strings.jobs.templates[v.template ?? ''] ?? v.template ?? '';
}

/** The entry in words (spec 0012, User experience); the note, if any, on its own line. */
export function entryWords(entry: HistoryEntry): { line: string; note?: string } {
  const v = entry.values;
  const period = periodLabel(Number(v.lineYear), Number(v.lineMonth));
  const date = v.date ? shortDate(v.date) : '';
  const note = v.note ?? undefined;
  switch (entry.kind) {
    case 'JobOpened':
      return {
        line:
          text.jobOpened(
            money(v.amount),
            template(v),
            periodLabel(Number(v.startYear), Number(v.startMonth)),
          ) + (v.quoteNumber ? text.fromQuote(v.quoteNumber) : ''),
      };
    case 'LineCollected':
      return {
        line:
          text.collected(period, money(v.collected), date) +
          (Number(v.rest ?? 0) > 0 ? text.rest(money(v.rest)) : ''),
        note,
      };
    case 'CollectionUndone':
      return { line: text.undone(period, money(v.collected), date), note };
    case 'JobCompleted':
      return { line: text.completed(Number(v.count), money(v.amount)) };
    case 'JobCancelled':
      return {
        line: text.cancelled(Number(v.count), money(v.amount), money(v.stillCollected)),
      };
    case 'QuoteSent':
      return { line: text.sent(Number(v.revision), money(v.amount)) };
    case 'QuoteHandedOver':
      return { line: text.handedOver(v.fromName ?? '', v.toName ?? '') };
    case 'QuoteWon':
      return { line: text.won(Number(v.revision), money(v.amount)) };
    case 'QuoteLost':
      return {
        line: text.lost(
          Number(v.revision),
          money(v.amount),
          strings.quotes.reasons[v.reason ?? ''] ?? v.reason ?? '',
        ),
      };
    default:
      return { line: text.abandoned(Number(v.revision), money(v.amount)) };
  }
}

type State =
  | { kind: 'loading' }
  | { kind: 'error' }
  | { kind: 'ready'; since: string; entries: HistoryEntry[]; hasMore: boolean };

/**
 * Spec 0012, R6: the "Geçmiş" section of a job or a quote — newest first, 50 at a time. A change of
 * `refresh` (an action on the page) reloads the first page, so the new entry shows at the top.
 */
export function History({
  subject,
  id,
  refresh,
}: {
  subject: Subject;
  id: string;
  refresh: number | string;
}) {
  const heading = useId();
  const [attempt, setAttempt] = useState(0);
  const base = `${subject}#${id}`;
  const key = `${base}#${refresh}#${attempt}`;
  const [answered, setAnswered] = useState<{ key: string; base: string; state: State } | null>(
    null,
  );
  const [more, setMore] = useState<{ busy: boolean; failed: boolean }>({
    busy: false,
    failed: false,
  });

  useEffect(() => {
    const leaving = new AbortController();
    void readHistory(subject, id, undefined, leaving.signal).then((answer) => {
      if (!leaving.signal.aborted) {
        setMore({ busy: false, failed: false });
        setAnswered({
          key,
          base,
          state:
            answer.kind === 'ok'
              ? {
                  kind: 'ready',
                  since: answer.data.since,
                  entries: answer.data.entries,
                  hasMore: answer.data.hasMore,
                }
              : { kind: 'error' },
        });
      }
    });
    return () => leaving.abort();
  }, [subject, id, base, key]);

  // While a refreshed history of the same job or quote is on its way, the one on screen stays.
  const state: State =
    answered &&
    (answered.key === key || (answered.base === base && answered.state.kind === 'ready'))
      ? answered.state
      : { kind: 'loading' };

  async function showMore(shown: HistoryEntry[]) {
    const last = shown.at(-1);
    if (!last || !answered) {
      return;
    }
    // The page the cursor came from: if an action reloads the first page meanwhile, this answer no
    // longer continues it and is dropped (review 0012, L-1).
    const from = answered.key;
    setMore({ busy: true, failed: false });
    const answer = await readHistory(subject, id, last.id, new AbortController().signal);
    if (answer.kind !== 'ok') {
      setMore({ busy: false, failed: true });
      return;
    }
    setMore({ busy: false, failed: false });
    setAnswered((now) =>
      now && now.key === from && now.state.kind === 'ready'
        ? {
            ...now,
            state: {
              ...now.state,
              entries: [...now.state.entries, ...answer.data.entries],
              hasMore: answer.data.hasMore,
            },
          }
        : now,
    );
  }

  return (
    // Loading marks the section busy instead of a second live region: the page's own status region
    // announces what the user did (spec 0008, review L-2).
    <section className="history" aria-labelledby={heading} aria-busy={state.kind === 'loading'}>
      <h2 id={heading}>{text.title}</h2>
      {state.kind === 'loading' && <p className="history-loading">{text.loading}</p>}
      {state.kind === 'error' && (
        <div role="alert" className="history-error">
          <p>{text.failed}</p>
          <button type="button" className="secondary" onClick={() => setAttempt((n) => n + 1)}>
            {text.retry}
          </button>
        </div>
      )}
      {state.kind === 'ready' && state.entries.length === 0 && (
        <p className="history-empty">
          {text.empty} {text.since(shortDate(state.since))}
        </p>
      )}
      {state.kind === 'ready' && state.entries.length > 0 && (
        <>
          <ol className="history-list">
            {state.entries.map((entry) => {
              const words = entryWords(entry);
              return (
                <li key={entry.id}>
                  <span className="history-when">
                    {entryTime(entry.at)} · {entry.actorName}
                  </span>
                  <span className="history-what">{words.line}</span>
                  {words.note && <span className="history-note">{words.note}</span>}
                </li>
              );
            })}
          </ol>
          <p className="field-hint">{text.since(shortDate(state.since))}</p>
          {more.failed && <p role="alert">{text.failed}</p>}
          {state.hasMore && (
            <button
              type="button"
              className="secondary"
              disabled={more.busy}
              onClick={() => void showMore(state.entries)}
            >
              {text.more}
            </button>
          )}
        </>
      )}
    </section>
  );
}
