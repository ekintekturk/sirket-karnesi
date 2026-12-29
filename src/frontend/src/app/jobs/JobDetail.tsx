import { useEffect, useRef, useState } from 'react';
import { exactAmount, fullAmount, longDate } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog';
import { NotFound } from '../../shared/ui/NotFound';
import { type BadgeTone, StateBadge } from '../../shared/ui/StateBadge';
import { periodLabel } from '../Scorecard';
import { History } from '../history/History';
import { CollectDialog } from './CollectDialog';
import {
  type ActionAnswer,
  type JobDetail as Detail,
  type RevenueLine,
  cancelJob,
  completeJob,
  readJob,
  undoCollection,
} from './jobsApi';
import { JobsNoAccess } from './JobsNoAccess';

const text = strings.jobs.detail;

type State =
  | { kind: 'loading' }
  | { kind: 'error' }
  | { kind: 'forbidden' }
  | { kind: 'notfound' }
  | { kind: 'ready'; detail: Detail };

type Open =
  | { kind: 'collect'; line: RevenueLine }
  | { kind: 'undo'; line: RevenueLine }
  | { kind: 'complete' }
  | { kind: 'cancel' };

type Message = { tone: 'info' | 'warn'; text: string };

/** The template in words: "Tek seferlik", "5 eşit taksit", "Aylık tekrarlı · bitiş Haziran 2027". */
export function templateWords(detail: Detail): string {
  if (detail.template === 'EqualInstallments') {
    return strings.jobs.templateWords.equal(Number(detail.installments));
  }
  if (detail.template === 'MonthlyRecurring') {
    return strings.jobs.templateWords.monthly(
      periodLabel(Number(detail.endYear), Number(detail.endMonth)),
    );
  }
  return strings.jobs.templates[detail.template] ?? detail.template;
}

function LineState({ line }: { line: RevenueLine }) {
  if (line.state === 'Collected') {
    return <StateBadge tone="collected">{text.collected}</StateBadge>;
  }
  if (line.state === 'Cancelled') {
    return <StateBadge tone="cancelled">{text.cancelled}</StateBadge>;
  }
  return line.overdue ? (
    <StateBadge tone="overdue">
      {`${text.overdue} · ${text.daysLate(Number(line.daysLate))}`}
    </StateBadge>
  ) : (
    <StateBadge tone="pending">{text.pending}</StateBadge>
  );
}

function quarterWords(line: RevenueLine): string {
  const amount = exactAmount(Number(line.amount));
  if (line.state === 'Collected') {
    return text.lineCollected(amount);
  }
  if (line.state === 'Cancelled') {
    return text.lineCancelled(amount);
  }
  return line.overdue
    ? text.lineOverdue(amount, text.daysLate(Number(line.daysLate)))
    : text.linePlanned(amount);
}

/**
 * A job and its revenue plan (spec 0007, R5, R7) with its actions (spec 0008): Owner collects,
 * undoes, completes and cancels; Finance collects; Sales reads.
 */
export function JobDetail({ id, role }: { id: string; role: string }) {
  const [attempt, setAttempt] = useState(0);
  const [answered, setAnswered] = useState<{ id: string; key: string; state: State } | null>(null);
  const [open, setOpen] = useState<Open | null>(null);
  const [busy, setBusy] = useState(false);
  const [failed, setFailed] = useState(false);
  const [message, setMessage] = useState<Message | null>(null);
  const said = useRef<HTMLDivElement>(null);
  const key = `${id}#${attempt}`;
  const viewer = role === 'Viewer';

  // After an action the button that opened it may be gone: focus goes to what happened (review 0008, L-3).
  // This runs after the dialog's own clean-up, which puts focus back on the opener.
  useEffect(() => {
    if (message) {
      said.current?.focus();
    }
  }, [message]);

  useEffect(() => {
    if (viewer) {
      return;
    }
    const leaving = new AbortController();
    void readJob(id, leaving.signal).then((answer) => {
      if (!leaving.signal.aborted) {
        setAnswered({
          id,
          key,
          state:
            answer.kind === 'ok'
              ? { kind: 'ready', detail: answer.data }
              : answer.kind === 'failed'
                ? { kind: 'error' }
                : { kind: answer.kind },
        });
      }
    });
    return () => leaving.abort();
  }, [viewer, id, key]);

  if (viewer) {
    return <JobsNoAccess />;
  }
  // While a refreshed plan is on its way, the one on screen stays.
  const state: State =
    answered?.key === key
      ? answered.state
      : answered?.id === id && answered.state.kind === 'ready'
        ? answered.state
        : { kind: 'loading' };
  if (state.kind === 'forbidden') {
    return <JobsNoAccess />;
  }
  if (state.kind === 'notfound') {
    return (
      <NotFound
        title={text.notFound.title}
        text={text.notFound.text}
        backHref="#/isler"
        backLabel={text.back}
      />
    );
  }
  if (state.kind === 'loading') {
    return (
      <div role="status" className="panel panel-loading">
        {text.loading}
      </div>
    );
  }
  if (state.kind === 'error') {
    return (
      <section role="alert" className="panel panel-error">
        <h2>{text.failed}</h2>
        <p>{strings.scorecard.error.text}</p>
        <button type="button" className="primary" onClick={() => setAttempt((n) => n + 1)}>
          {strings.scorecard.error.retry}
        </button>{' '}
        <a className="secondary" href="#/isler">
          {text.back}
        </a>
      </section>
    );
  }

  const { detail } = state;
  const { job, source, lines } = detail;
  const version = Number(detail.version);
  const contract = Number(job.contractAmount);
  const cancelled = job.state === 'Cancelled';
  const owner = role === 'Owner';
  const mayCollect = (owner || role === 'Finance') && !cancelled;
  const mayUndo = owner && !cancelled;
  const mayComplete = owner && job.state === 'Active';
  const mayCancel = owner && !cancelled;
  const withActions = mayCollect || mayUndo;
  const inQuarter = lines.filter(
    (l) =>
      Number(l.year) === Number(detail.quarterYear) &&
      Math.ceil(Number(l.month) / 3) === Number(detail.quarter),
  );

  const close = () => {
    setOpen(null);
    setFailed(false);
  };
  const refresh = (next: Message) => {
    close();
    setMessage(next);
    setAttempt((n) => n + 1);
  };
  const refused = (code: string) =>
    refresh({ tone: 'warn', text: text.refused[code] ?? text.refused.state_changed ?? '' });
  async function act(ask: () => Promise<ActionAnswer>, done: string) {
    setBusy(true);
    const answer = await ask();
    setBusy(false);
    if (answer.kind === 'ok') {
      refresh({ tone: 'info', text: done });
    } else if (answer.kind === 'refused') {
      refused(answer.code);
    } else {
      setFailed(true);
    }
  }

  return (
    <div className="job">
      <nav aria-label={text.breadcrumb} className="breadcrumb">
        <a href="#/isler">{strings.jobs.title}</a> <span aria-hidden="true">/</span> {job.number}
      </nav>
      <div className="job-head">
        <div>
          <h1>{job.title}</h1>
          <p className="job-source">
            {source ? (
              <>
                {text.source} <a href="#/teklifler">{source.number}</a>{' '}
                {text.sourceRest(
                  Number(source.revision),
                  fullAmount(Number(source.amount)),
                  fullAmount(contract),
                )}
              </>
            ) : (
              text.withoutQuote
            )}
            {' · '}
            {job.customerName} · {text.responsible(job.responsibleName)}
          </p>
        </div>
        {(mayComplete || mayCancel) && (
          <div className="job-actions">
            {mayComplete && (
              <button
                type="button"
                className="secondary"
                onClick={() => setOpen({ kind: 'complete' })}
              >
                {text.complete}
              </button>
            )}
            {mayCancel && (
              <button
                type="button"
                className="secondary danger"
                onClick={() => setOpen({ kind: 'cancel' })}
              >
                {text.cancelJob}
              </button>
            )}
          </div>
        )}
      </div>
      {cancelled && <p className="notice notice-warn">{text.cancelledBanner}</p>}
      {/* Always rendered, only its text changes, so a screen reader announces it (review 0008, L-2). */}
      <div role="status" className="status-region" ref={said} tabIndex={-1}>
        {message && (
          <p className={`notice ${message.tone === 'warn' ? 'notice-warn' : 'notice-info'}`}>
            {message.text}
          </p>
        )}
      </div>
      <aside className="job-info" aria-label={text.info}>
        <section className="job-card">
          <h2>{text.info}</h2>
          <dl>
            <dt>{text.stateLabel}</dt>
            <dd>
              <StateBadge tone={job.state.toLowerCase() as BadgeTone}>
                {strings.jobs.states[job.state] ?? job.state}
              </StateBadge>
            </dd>
            <dt>{text.contract}</dt>
            <dd>
              {exactAmount(contract)} {text.exclVat}
            </dd>
            <dt>{text.start}</dt>
            <dd>{periodLabel(detail.startYear, detail.startMonth)}</dd>
            <dt>{text.template}</dt>
            <dd>{templateWords(detail)}</dd>
            <dt>{text.quarter(Number(detail.quarter), Number(detail.quarterYear))}</dt>
            <dd>{text.quarterPlanned(exactAmount(Number(detail.quarterPlanned)))}</dd>
          </dl>
        </section>
        <section className="job-card">
          <h2>{text.byMonth}</h2>
          {inQuarter.length === 0 ? (
            <p>{text.noLines}</p>
          ) : (
            <dl>
              {inQuarter.map((line) => (
                <div key={line.id}>
                  <dt>{periodLabel(line.year, line.month)}</dt>
                  <dd>{quarterWords(line)}</dd>
                </div>
              ))}
            </dl>
          )}
        </section>
      </aside>
      <section className="job-plan" aria-labelledby="gelir-plani">
        <h2 id="gelir-plani">
          {text.plan} ({templateWords(detail)})
        </h2>
        <div className="table-wrap">
          <table>
            <caption className="visually-hidden">{text.planCaption}</caption>
            <thead>
              <tr>
                <th scope="col">{text.period}</th>
                <th scope="col" className="num">
                  {text.planned}
                </th>
                <th scope="col">{text.state}</th>
                <th scope="col">{text.collectedOn}</th>
                <th scope="col">{text.note}</th>
                <th scope="col">{text.actions}</th>
              </tr>
            </thead>
            <tbody>
              {lines.map((line) => {
                const period = periodLabel(line.year, line.month);
                const amount = exactAmount(Number(line.amount));
                return (
                  <tr key={line.id}>
                    <th scope="row">{period}</th>
                    <td className="num">{amount}</td>
                    <td>
                      <LineState line={line} />
                    </td>
                    <td>{line.collectedOn ? longDate(line.collectedOn) : '—'}</td>
                    <td className="note-cell">{line.note ?? '—'}</td>
                    <td>
                      {line.state === 'Pending' && mayCollect && (
                        <button
                          type="button"
                          className="link-button"
                          aria-label={text.collectLabel(period, amount)}
                          onClick={() => setOpen({ kind: 'collect', line })}
                        >
                          {text.collect}
                        </button>
                      )}
                      {line.state === 'Collected' && mayUndo && (
                        <button
                          type="button"
                          className="link-button"
                          aria-label={text.undoLabel(period, amount)}
                          onClick={() => setOpen({ kind: 'undo', line })}
                        >
                          {text.undo}
                        </button>
                      )}
                      {!withActions && '—'}
                    </td>
                  </tr>
                );
              })}
            </tbody>
            <tfoot>
              <tr>
                <th scope="row">{strings.jobs.dialog.total}</th>
                <td className="num">{exactAmount(contract)}</td>
                <td colSpan={4}>
                  {text.totals(
                    exactAmount(Number(job.collected)),
                    exactAmount(Number(detail.overdue)),
                    exactAmount(Number(job.remaining)),
                  )}
                </td>
              </tr>
            </tfoot>
          </table>
        </div>
        <p className="field-hint">{text.overdueNote}</p>
      </section>
      {(owner || role === 'Finance') && <History subject="job" id={job.id} refresh={attempt} />}

      {open?.kind === 'collect' && (
        <CollectDialog
          jobId={job.id}
          line={open.line}
          version={version}
          today={detail.today}
          earliest={detail.earliestCollection}
          onDone={(done) => refresh({ tone: 'info', text: done })}
          onRefused={refused}
          onClose={close}
        />
      )}
      {open?.kind === 'undo' && (
        <ConfirmDialog
          title={text.undoConfirm.title}
          subtitle={`${periodLabel(open.line.year, open.line.month)} · ${exactAmount(Number(open.line.amount))}${open.line.collectedOn ? ` · ${longDate(open.line.collectedOn)}` : ''}`}
          confirmLabel={text.undoConfirm.confirm}
          busy={busy}
          error={failed ? text.refused.failed : undefined}
          onConfirm={() =>
            void act(() => undoCollection(job.id, open.line.id, version), text.done.undone)
          }
          onClose={close}
        >
          <p>{text.undoConfirm.text}</p>
        </ConfirmDialog>
      )}
      {open?.kind === 'complete' && (
        <ConfirmDialog
          title={text.completeConfirm.title}
          subtitle={`${job.number} · ${job.title}`}
          confirmLabel={text.completeConfirm.confirm}
          busy={busy}
          error={failed ? text.refused.failed : undefined}
          onConfirm={() => void act(() => completeJob(job.id, version), text.done.completed)}
          onClose={close}
        >
          <p>
            {text.completeConfirm.text(
              Number(detail.pendingCount),
              exactAmount(Number(detail.pendingAmount)),
            )}
          </p>
        </ConfirmDialog>
      )}
      {open?.kind === 'cancel' && (
        <ConfirmDialog
          title={text.cancelConfirm.title}
          subtitle={`${job.number} · ${job.title}`}
          confirmLabel={text.cancelConfirm.confirm}
          tone="danger"
          busy={busy}
          error={failed ? text.refused.failed : undefined}
          onConfirm={() => void act(() => cancelJob(job.id, version), text.done.cancelled)}
          onClose={close}
        >
          <p>
            {text.cancelConfirm.text(
              Number(detail.pendingCount),
              exactAmount(Number(detail.pendingAmount)),
              exactAmount(Number(job.collected)),
            )}
          </p>
        </ConfirmDialog>
      )}
    </div>
  );
}
