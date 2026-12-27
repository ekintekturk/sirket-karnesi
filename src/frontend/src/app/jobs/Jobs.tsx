import { useEffect, useState } from 'react';
import { shortAmount } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { type Person, listResponsibles } from '../quotes/pipelineApi';
import type { Month } from './allocation';
import { type JobPage, listJobs } from './jobsApi';
import { JobsNoAccess } from './JobsNoAccess';
import { OpenJobDialog } from './OpenJobDialog';

const text = strings.jobs;

type State =
  | { kind: 'loading' }
  | { kind: 'error' }
  | { kind: 'forbidden' }
  | { kind: 'ready'; page: JobPage };

const money = (value: number | string) => shortAmount(Number(value));

/** "İşler ve Gelir" (spec 0007, R6, R8): the jobs the caller may see, newest first, 50 a page. */
export function Jobs({ role, current }: { role: string; current: Month }) {
  const [responsible, setResponsible] = useState('');
  const [page, setPage] = useState(1);
  const [attempt, setAttempt] = useState(0);
  const [answered, setAnswered] = useState<{ key: string; state: State } | null>(null);
  const [people, setPeople] = useState<Person[]>([]);
  const [creating, setCreating] = useState(false);

  const viewer = role === 'Viewer';
  const seesEveryone = role === 'Owner' || role === 'Finance';
  const mayOpen = role === 'Owner';
  const key = `${responsible}#${page}#${attempt}`;

  useEffect(() => {
    if (viewer) {
      return;
    }
    const leaving = new AbortController();
    void listJobs(responsible, page, leaving.signal).then((answer) => {
      if (!leaving.signal.aborted) {
        setAnswered({
          key,
          state:
            answer.kind === 'ok'
              ? { kind: 'ready', page: answer.data }
              : answer.kind === 'forbidden'
                ? { kind: 'forbidden' }
                : { kind: 'error' },
        });
      }
    });
    return () => leaving.abort();
  }, [viewer, responsible, page, key]);

  useEffect(() => {
    if (!seesEveryone) {
      return;
    }
    const leaving = new AbortController();
    void listResponsibles(leaving.signal).then((answer) => {
      if (!leaving.signal.aborted && answer.kind === 'ok') {
        setPeople(answer.data);
      }
    });
    return () => leaving.abort();
  }, [seesEveryone]);

  if (viewer) {
    return <JobsNoAccess />;
  }
  const state: State = answered?.key === key ? answered.state : { kind: 'loading' };
  if (state.kind === 'forbidden') {
    return <JobsNoAccess />;
  }
  const data = state.kind === 'ready' ? state.page : null;
  const pages = data ? Math.max(1, Math.ceil(Number(data.totalRows) / Number(data.pageSize))) : 1;
  const unfiltered = responsible === '';

  return (
    <div className="pipeline jobs">
      <div className="pipeline-head">
        <div>
          <h1>
            {role === 'Sales' ? text.activeTotalSales : text.activeTotal} —{' '}
            {data ? money(data.activeTotal) : '…'}
          </h1>
          {data && (
            <p className="pipeline-sub">
              {text.sub(
                Number(data.activeCount),
                money(data.plannedThisMonth),
                money(data.overdue),
              )}
              {!mayOpen && ` · ${text.readOnly}`}
            </p>
          )}
        </div>
        {mayOpen && (
          <button type="button" className="primary" onClick={() => setCreating(true)}>
            {text.newJob}
          </button>
        )}
      </div>

      {seesEveryone && (
        <div className="filters">
          <label>
            {text.responsibleFilter}{' '}
            <select
              value={responsible}
              onChange={(e) => {
                setResponsible(e.target.value);
                setPage(1);
              }}
            >
              <option value="">{text.everyone}</option>
              {people.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
          </label>
        </div>
      )}

      {state.kind === 'loading' && (
        <div role="status" className="panel panel-loading">
          {text.loading}
          <span className="skeleton" aria-hidden="true" />
          <span className="skeleton" aria-hidden="true" />
        </div>
      )}

      {state.kind === 'error' && (
        <section role="alert" className="panel panel-error">
          <h2>{strings.scorecard.error.title}</h2>
          <p>{strings.scorecard.error.text}</p>
          <button type="button" className="primary" onClick={() => setAttempt((n) => n + 1)}>
            {strings.scorecard.error.retry}
          </button>
        </section>
      )}

      {data && data.rows.length === 0 && !unfiltered && (
        <p className="panel panel-nomatch">{text.noMatch}</p>
      )}

      {data && data.rows.length === 0 && unfiltered && (
        <section className="panel panel-empty">
          <h2>{text.empty.title}</h2>
          <p>{text.empty.text}</p>
          {mayOpen && (
            <button type="button" className="primary" onClick={() => setCreating(true)}>
              {text.newJob}
            </button>
          )}
        </section>
      )}

      {data && data.rows.length > 0 && (
        <div className="table-wrap">
          <table>
            <caption className="visually-hidden">{text.tableCaption}</caption>
            <thead>
              <tr>
                <th scope="col">{text.columns.job}</th>
                <th scope="col">{text.columns.customer}</th>
                <th scope="col" className="num">
                  {text.columns.contract}
                </th>
                <th scope="col">{text.columns.state}</th>
                <th scope="col" className="num">
                  {text.columns.collected}
                </th>
                <th scope="col" className="num">
                  {text.columns.remaining}
                </th>
                {seesEveryone && <th scope="col">{text.columns.responsible}</th>}
              </tr>
            </thead>
            <tbody>
              {data.rows.map((row) => (
                <tr key={row.id}>
                  <td>
                    <a className="row-link" href={`#/isler/${row.id}`}>
                      {row.title}
                    </a>
                    <div className="row-sub">
                      {row.number} · {row.quoteNumber ?? text.withoutQuote}
                    </div>
                  </td>
                  <td>{row.customerName}</td>
                  <td className="num">{money(row.contractAmount)}</td>
                  <td>
                    <span className={`badge badge-${row.state.toLowerCase()}`}>
                      {text.states[row.state] ?? row.state}
                    </span>
                  </td>
                  <td className="num">{money(row.collected)}</td>
                  <td className="num">{money(row.remaining)}</td>
                  {seesEveryone && <td>{row.responsibleName}</td>}
                </tr>
              ))}
            </tbody>
          </table>
          {pages > 1 && (
            <nav className="pager" aria-label={text.tableCaption}>
              <button
                type="button"
                className="secondary"
                disabled={page <= 1}
                onClick={() => setPage(page - 1)}
              >
                {text.previous}
              </button>
              <span>{text.pageOf(page, pages)}</span>
              <button
                type="button"
                className="secondary"
                disabled={page >= pages}
                onClick={() => setPage(page + 1)}
              >
                {text.next}
              </button>
            </nav>
          )}
        </div>
      )}

      {creating && (
        <OpenJobDialog
          source={{ kind: 'direct', people }}
          current={current}
          onClose={() => setCreating(false)}
          onOpened={(id) => {
            setCreating(false);
            window.location.hash = `#/isler/${id}`;
          }}
        />
      )}
    </div>
  );
}
