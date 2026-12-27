import { useEffect, useState } from 'react';
import { exactAmount, fullAmount } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { periodLabel } from '../Scorecard';
import { type JobDetail as Detail, getJob } from './jobsApi';
import { JobsNoAccess } from './JobsNoAccess';

const text = strings.jobs.detail;

type State =
  | { kind: 'loading' }
  | { kind: 'error' }
  | { kind: 'forbidden' }
  | { kind: 'ready'; detail: Detail };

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

/** A job and its revenue plan (spec 0007, R5, R7), read only in this spec. */
export function JobDetail({ id, role }: { id: string; role: string }) {
  const [attempt, setAttempt] = useState(0);
  const [answered, setAnswered] = useState<{ key: string; state: State } | null>(null);
  const key = `${id}#${attempt}`;
  const viewer = role === 'Viewer';

  useEffect(() => {
    if (viewer) {
      return;
    }
    const leaving = new AbortController();
    void getJob(id, leaving.signal).then((answer) => {
      if (!leaving.signal.aborted) {
        setAnswered({
          key,
          state:
            answer.kind === 'ok'
              ? { kind: 'ready', detail: answer.data }
              : answer.kind === 'forbidden'
                ? { kind: 'forbidden' }
                : { kind: 'error' },
        });
      }
    });
    return () => leaving.abort();
  }, [viewer, id, key]);

  if (viewer) {
    return <JobsNoAccess />;
  }
  const state: State = answered?.key === key ? answered.state : { kind: 'loading' };
  if (state.kind === 'forbidden') {
    return <JobsNoAccess />;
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
  const contract = Number(job.contractAmount);
  const inQuarter = lines.filter(
    (l) =>
      Number(l.year) === Number(detail.quarterYear) &&
      Math.ceil(Number(l.month) / 3) === Number(detail.quarter),
  );
  return (
    <div className="job">
      <nav aria-label={text.breadcrumb} className="breadcrumb">
        <a href="#/isler">{strings.jobs.title}</a> <span aria-hidden="true">/</span> {job.number}
      </nav>
      <div className="job-head">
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
      <div className="job-body">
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
                </tr>
              </thead>
              <tbody>
                {lines.map((line) => (
                  <tr key={`${line.year}-${line.month}`}>
                    <th scope="row">{periodLabel(line.year, line.month)}</th>
                    <td className="num">{exactAmount(Number(line.amount))}</td>
                    <td>
                      {line.overdue ? (
                        <span className="badge badge-overdue">
                          {text.overdue} · {text.daysLate(Number(line.daysLate))}
                        </span>
                      ) : (
                        <span className="badge badge-pending">{text.pending}</span>
                      )}
                    </td>
                    <td>—</td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr>
                  <th scope="row">{strings.jobs.dialog.total}</th>
                  <td className="num">{exactAmount(contract)}</td>
                  <td colSpan={2}>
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
        <aside className="job-info" aria-label={text.info}>
          <section className="job-card">
            <h2>{text.info}</h2>
            <dl>
              <dt>{text.stateLabel}</dt>
              <dd>
                <span className={`badge badge-${job.state.toLowerCase()}`}>
                  {strings.jobs.states[job.state] ?? job.state}
                </span>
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
                  <div key={`${line.year}-${line.month}`}>
                    <dt>{periodLabel(line.year, line.month)}</dt>
                    <dd>
                      {line.overdue
                        ? text.lineOverdue(
                            exactAmount(Number(line.amount)),
                            text.daysLate(Number(line.daysLate)),
                          )
                        : text.linePlanned(exactAmount(Number(line.amount)))}
                    </dd>
                  </div>
                ))}
              </dl>
            )}
          </section>
        </aside>
      </div>
    </div>
  );
}
