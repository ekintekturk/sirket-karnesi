import { useEffect, useState } from 'react';
import { shortAmount } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { NewQuoteDialog } from './NewQuoteDialog';
import { NoAccess } from './NoAccess';
import {
  type Filters,
  type Person,
  type QuotePage,
  amountOf,
  listQuotes,
  listResponsibles,
} from './pipelineApi';
import type { Month } from '../jobs/allocation';
import { QuoteDetail } from './QuoteDetail';

const text = strings.quotes;
const percentFormat = new Intl.NumberFormat('tr-TR', {
  style: 'percent',
  maximumFractionDigits: 0,
});

/** Spec 0006, R5: "%75"; no won or lost quote this quarter → "—". */
function percent(rate: number | string | null | undefined): string {
  return rate == null ? text.noAge : percentFormat.format(Number(rate));
}

type State =
  | { kind: 'loading' }
  | { kind: 'error' }
  | { kind: 'forbidden' }
  | { kind: 'ready'; page: QuotePage };

/** An answer belongs to the request it was asked for; until it comes the page is loading. */
type Answered = { key: string; state: State };

const initial: Filters = { state: 'open', period: 'all', responsible: '', page: 1 };

/** Spec 0005, R5, R6: the pipeline as the signed-in user may see it. */
export function Pipeline({ role, current }: { role: string; current?: Month }) {
  const [filters, setFilters] = useState<Filters>(initial);
  const [answered, setAnswered] = useState<Answered | null>(null);
  const [people, setPeople] = useState<Person[]>([]);
  const [selected, setSelected] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [attempt, setAttempt] = useState(0);

  const viewer = role === 'Viewer';
  const mayOpen = role === 'Owner' || role === 'Sales';
  const seesEveryone = role === 'Owner' || role === 'Finance';

  useEffect(() => {
    if (viewer) {
      return;
    }
    const leaving = new AbortController();
    const asked = `${JSON.stringify(filters)}#${attempt}`;
    void listQuotes(filters, leaving.signal).then((answer) => {
      if (leaving.signal.aborted) {
        return;
      }
      setAnswered({
        key: asked,
        state:
          answer.kind === 'ok'
            ? { kind: 'ready', page: answer.data }
            : answer.kind === 'forbidden'
              ? { kind: 'forbidden' }
              : { kind: 'error' },
      });
    });
    return () => leaving.abort();
  }, [filters, attempt, viewer]);

  const key = `${JSON.stringify(filters)}#${attempt}`;
  const state: State = answered?.key === key ? answered.state : { kind: 'loading' };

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

  if (viewer || state.kind === 'forbidden') {
    return <NoAccess />;
  }

  const change = (next: Partial<Filters>) => setFilters({ ...filters, page: 1, ...next });
  const page = state.kind === 'ready' ? state.page : null;
  // The first-use message only when no filter can be hiding a quote (review 0005, L-1).
  const unfiltered =
    filters.state === initial.state &&
    filters.period === initial.period &&
    filters.responsible === initial.responsible;
  const pages = page?.page
    ? Math.max(1, Math.ceil(Number(page.totalRows) / Number(page.pageSize)))
    : 1;

  return (
    <div className="pipeline">
      <div className="pipeline-head">
        <div>
          <h1>
            {role === 'Sales' ? text.openTotalSales : text.openTotal} —{' '}
            {page ? shortAmount(amountOf(page.openTotal)) : '…'}
          </h1>
          {page && (
            <p className="pipeline-sub">
              <span>{text.openCount(Number(page.openCount))}</span>
              {page.figures && (
                <span>
                  {' · '}
                  {text.figures(
                    Number(page.figures.won),
                    Number(page.figures.lost),
                    percent(page.figures.winRateByCount),
                    percent(page.figures.winRateByAmount),
                  )}
                </span>
              )}
            </p>
          )}
        </div>
        {mayOpen && (
          <button type="button" className="primary" onClick={() => setCreating(true)}>
            {text.newQuote}
          </button>
        )}
      </div>

      <div className="filters" role="group" aria-label={text.filters.label}>
        <label>
          {text.filters.state}{' '}
          <select value={filters.state} onChange={(e) => change({ state: e.target.value })}>
            {Object.entries(text.stateFilter).map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </label>
        <label>
          {text.filters.period}{' '}
          <select value={filters.period} onChange={(e) => change({ period: e.target.value })}>
            {Object.entries(text.periodFilter).map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </label>
        {seesEveryone && (
          <label>
            {text.filters.responsible}{' '}
            <select
              value={filters.responsible}
              onChange={(e) => change({ responsible: e.target.value })}
            >
              <option value="">{text.filters.all}</option>
              {people.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
          </label>
        )}
      </div>

      {state.kind === 'loading' && (
        <div role="status" className="panel panel-loading">
          <p>{text.loading}</p>
          <div className="bar bar-short" />
          <div className="bar bar-medium" />
          <div className="bar bar-block" />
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

      {page && page.rows.length === 0 && !unfiltered && (
        <p className="panel panel-nomatch">{text.noMatch}</p>
      )}

      {page && page.rows.length === 0 && unfiltered && (
        <section className="panel panel-empty">
          <h2>{text.empty.title}</h2>
          <p>{text.empty.text}</p>
          {mayOpen && (
            <button type="button" className="primary" onClick={() => setCreating(true)}>
              {text.newQuote}
            </button>
          )}
        </section>
      )}

      {page && page.rows.length > 0 && (
        <div className="pipeline-body">
          <div className="table-wrap">
            <table>
              <caption className="visually-hidden">{text.tableCaption}</caption>
              <thead>
                <tr>
                  <th scope="col">{text.columns.quote}</th>
                  <th scope="col">{text.columns.customer}</th>
                  <th scope="col" className="num">
                    {text.columns.amount}
                  </th>
                  <th scope="col">{text.columns.state}</th>
                  <th scope="col" className="num">
                    {text.columns.age}
                  </th>
                  {seesEveryone && <th scope="col">{text.columns.responsible}</th>}
                </tr>
              </thead>
              <tbody>
                {page.rows.map((row) => (
                  <tr key={row.id} className={row.id === selected ? 'selected' : ''}>
                    <td>
                      <button
                        type="button"
                        className="row-link"
                        aria-current={row.id === selected ? 'true' : undefined}
                        onClick={() => setSelected(row.id)}
                      >
                        {row.title}
                        {row.id === selected && (
                          <span className="visually-hidden">, {text.detail.selected}</span>
                        )}
                      </button>
                      <div className="row-sub">
                        {row.number} · R{row.currentRevision}
                      </div>
                    </td>
                    <td>{row.customerName}</td>
                    <td className="num">{shortAmount(amountOf(row.amount))}</td>
                    <td>
                      <span className={`badge badge-${row.state.toLowerCase()}`}>
                        {text.states[row.state] ?? row.state}
                      </span>
                      {row.jobId && row.jobNumber && (
                        <>
                          {' '}
                          <a className="job-link" href={`#/isler/${row.jobId}`}>
                            {row.jobNumber}
                          </a>
                        </>
                      )}
                    </td>
                    <td className="num">
                      {row.ageDays === null || row.ageDays === undefined
                        ? text.noAge
                        : text.age(Number(row.ageDays))}
                    </td>
                    {seesEveryone && <td>{row.responsibleName}</td>}
                  </tr>
                ))}
              </tbody>
            </table>
            {page.page && pages > 1 && (
              <nav className="pager" aria-label={text.tableCaption}>
                <button
                  type="button"
                  className="secondary"
                  disabled={filters.page <= 1}
                  onClick={() => setFilters({ ...filters, page: filters.page - 1 })}
                >
                  {text.previous}
                </button>
                <span>{text.pageOf(filters.page, pages)}</span>
                <button
                  type="button"
                  className="secondary"
                  disabled={filters.page >= pages}
                  onClick={() => setFilters({ ...filters, page: filters.page + 1 })}
                >
                  {text.next}
                </button>
              </nav>
            )}
          </div>
          {selected && (
            <QuoteDetail
              key={selected}
              id={selected}
              role={role}
              people={people}
              thisMonth={current}
              onChanged={() => setAttempt((n) => n + 1)}
            />
          )}
        </div>
      )}

      {creating && (
        <NewQuoteDialog
          role={role}
          people={people}
          onClose={() => setCreating(false)}
          onOpened={(id) => {
            setCreating(false);
            setFilters(initial);
            setSelected(id);
            setAttempt((n) => n + 1);
          }}
        />
      )}
    </div>
  );
}
