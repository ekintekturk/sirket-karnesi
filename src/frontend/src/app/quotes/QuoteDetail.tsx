import { useEffect, useState } from 'react';
import { api } from '../../shared/api/client';
import { fullAmount, shortDate } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { CloseDialog } from './CloseDialog';
import { CustomerForm } from './CustomerForm';
import { Dialog } from '../../shared/ui/Dialog';
import {
  type ActionAnswer,
  type Person,
  type QuoteDetail as Detail,
  amountOf,
  getQuote,
  sendQuote,
} from './pipelineApi';
import type { Month } from '../jobs/allocation';
import { OpenJobDialog } from '../jobs/OpenJobDialog';
import { ReviseDialog } from './ReviseDialog';
import { History } from '../history/History';

const text = strings.quotes.detail;

const browserMonth = (): Month => {
  const now = new Date();
  return { year: now.getFullYear(), month: now.getMonth() + 1 };
};

/** The selected quote: revisions, customer card and the actions the user may take (R5, R6). */
export function QuoteDetail({
  id,
  role,
  people,
  onChanged,
  thisMonth = browserMonth(),
}: {
  id: string;
  role: string;
  people: Person[];
  onChanged: () => void;
  /** The organization's current month, the job dialog's default start (spec 0007, R4). */
  thisMonth?: Month;
}) {
  const [answered, setAnswered] = useState<{ key: string; detail: Detail | null } | null>(null);
  // Tied to the quote it happened on, so the next selection starts clean (review 0005, L-4).
  const [handOverFailed, setHandOverFailed] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const [handTo, setHandTo] = useState('');
  const [version, setVersion] = useState(0);
  const [acting, setActing] = useState<'revise' | 'close' | 'job' | null>(null);
  const [sending, setSending] = useState(false);
  // Tied to the quote it happened on, as handOverFailed (spec 0006, R4).
  const [refused, setRefused] = useState<{ id: string; message: string } | null>(null);
  // Spec 0012 (plan round 1, M-3): every successful action, the hand-over included, reloads the history.
  const [acted, setActed] = useState(0);

  useEffect(() => {
    const leaving = new AbortController();
    const asked = `${id}#${version}`;
    void getQuote(id, leaving.signal).then((answer) => {
      if (!leaving.signal.aborted) {
        setAnswered({ key: asked, detail: answer.kind === 'ok' ? answer.data : null });
      }
    });
    return () => leaving.abort();
  }, [id, version]);

  const current = answered?.key === `${id}#${version}` ? answered : null;
  const detail = current?.detail ?? null;
  const failed = current !== null && current.detail === null;

  const mayEdit = role === 'Owner' || role === 'Sales';

  function finished(answer: ActionAnswer, outcome?: string) {
    setActing(null);
    if (answer.kind === 'ok') {
      setRefused(null);
      setVersion((v) => v + 1);
      setActed((n) => n + 1);
      onChanged();
      // Spec 0007, R1: the Owner's Kazanıldı goes on to the job dialog once the result is saved.
      if (outcome === 'Won' && role === 'Owner') {
        setActing('job');
      }
      return;
    }
    setRefused({ id, message: answer.kind === 'conflict' ? text.conflict : text.actionFailed });
  }

  async function send(seen: number) {
    setSending(true);
    const answer = await sendQuote(id, seen);
    setSending(false);
    finished(answer);
  }

  async function handOver() {
    if (!handTo) {
      return;
    }
    setHandOverFailed(null);
    try {
      const { response } = await api.PUT('/api/quotes/{id}/responsible', {
        params: { path: { id } },
        body: { responsibleUserId: handTo },
      });
      if (response.ok) {
        setHandTo('');
        setActed((n) => n + 1);
        onChanged();
        return;
      }
    } catch {
      // the network failed: the same message as a refusal
    }
    setHandOverFailed(id);
  }

  if (failed) {
    return (
      <aside className="panel detail" aria-label={text.title}>
        <p role="alert">{strings.scorecard.error.title}</p>
      </aside>
    );
  }
  if (!detail) {
    return (
      <aside className="panel detail" aria-label={text.title}>
        <p role="status">{text.loading}</p>
      </aside>
    );
  }

  const { quote, customer, revisions, result } = detail;
  const last = revisions.length - 1;
  const closed = result != null;
  const mayAct = mayEdit && !closed;
  return (
    <aside className="panel detail" aria-labelledby="secili-teklif">
      <h2 id="secili-teklif" className="detail-label">
        {text.title}
      </h2>
      <p className="detail-number">
        {quote.number} · R{quote.currentRevision}
      </p>
      <h3>{quote.title}</h3>
      <p className="detail-state">
        <span className={`badge badge-${quote.state.toLowerCase()}`}>
          {strings.quotes.states[quote.state] ?? quote.state}
        </span>{' '}
        {text.responsible(quote.responsibleName)}
      </p>
      <p className="detail-amount">{fullAmount(amountOf(quote.amount))}</p>
      {refused?.id === id && (
        <p role="alert" className="notice notice-error">
          {refused.message}
        </p>
      )}
      {result && (
        <div className="detail-result">
          <p>
            <strong>
              {text.result(
                strings.quotes.outcomes[result.outcome] ?? result.outcome,
                result.reason ? (strings.quotes.reasons[result.reason] ?? result.reason) : null,
              )}
            </strong>
          </p>
          <p className="field-hint">
            {text.closedBy(shortDate(String(result.closedOn)), result.closedByName)}
          </p>
          {result.note && <p>{text.note(result.note)}</p>}
        </div>
      )}
      {result && <p className="field-hint">{text.closedHint}</p>}
      {quote.state === 'Won' && quote.jobId && quote.jobNumber && (
        <p className="detail-job">
          <a href={`#/isler/${quote.jobId}`}>{strings.jobs.jobOf(quote.jobNumber)}</a>
        </p>
      )}
      {quote.state === 'Won' && !quote.jobId && role === 'Owner' && (
        <div className="detail-actions">
          <button type="button" className="primary" onClick={() => setActing('job')}>
            {strings.jobs.openJob}
          </button>
        </div>
      )}
      {mayAct && (
        <div className="detail-actions">
          <button type="button" className="primary" onClick={() => setActing('revise')}>
            {text.revise}
          </button>
          {(quote.state === 'Draft' || quote.state === 'Revising') && (
            <button
              type="button"
              className="secondary"
              disabled={sending}
              onClick={() => void send(Number(detail.version))}
            >
              {text.send}
            </button>
          )}
          <button type="button" className="secondary" onClick={() => setActing('close')}>
            {text.close}
          </button>
        </div>
      )}
      {mayAct && quote.state === 'Draft' && <p className="field-hint">{text.draftCloses}</p>}
      <h4>{text.revisions}</h4>
      <ol className="revisions">
        {revisions.map((r, index) => (
          <li key={r.revisionNo}>
            <strong>R{r.revisionNo}</strong> {fullAmount(amountOf(r.amount))}
            <span className="revision-date">
              {shortDate(String(r.createdOn))}
              {index === last && ` · ${text.current}`}
            </span>
            {r.scopeNote && <p className="revision-note">{r.scopeNote}</p>}
          </li>
        ))}
      </ol>
      <h4>{text.customer}</h4>
      <p className="detail-customer">
        <strong>{customer.name}</strong>
        {customer.contact && (
          <>
            <br />
            {customer.contact}
          </>
        )}
        {customer.tags.length > 0 && (
          <>
            <br />
            {customer.tags.map((tag) => (
              <span key={tag} className="tag">
                {tag}
              </span>
            ))}
          </>
        )}
      </p>
      {mayEdit && (
        <button type="button" className="secondary" onClick={() => setEditing(true)}>
          {text.edit}
        </button>
      )}
      {role === 'Owner' && !closed && (
        <div className="field">
          <label htmlFor="devir">{text.handOver}</label>
          <div className="picked">
            <select id="devir" value={handTo} onChange={(e) => setHandTo(e.target.value)}>
              <option value="">{quote.responsibleName}</option>
              {people
                .filter((p) => p.id !== quote.responsibleUserId)
                .map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.name}
                  </option>
                ))}
            </select>
            <button
              type="button"
              className="secondary"
              disabled={!handTo}
              onClick={() => void handOver()}
            >
              {text.handOverSave}
            </button>
          </div>
          {handOverFailed === id && (
            <p role="alert" className="field-error">
              {text.handOverFailed}
            </p>
          )}
        </div>
      )}
      {(role === 'Owner' || role === 'Sales') && (
        <History subject="quote" id={quote.id} refresh={acted} />
      )}
      {acting === 'revise' && (
        <ReviseDialog detail={detail} onDone={finished} onClose={() => setActing(null)} />
      )}
      {acting === 'close' && (
        <CloseDialog detail={detail} onDone={finished} onClose={() => setActing(null)} />
      )}
      {acting === 'job' && (
        <OpenJobDialog
          source={{
            kind: 'quote',
            quoteId: quote.id,
            number: quote.number,
            revision: Number(quote.currentRevision),
            amount: amountOf(quote.amount),
            title: quote.title,
            customerName: customer.name,
          }}
          current={thisMonth}
          onClose={() => setActing(null)}
          onOpened={(jobId) => {
            setActing(null);
            window.location.hash = `#/isler/${jobId}`;
          }}
        />
      )}
      {editing && (
        <Dialog title={strings.quotes.customer.editTitle} onClose={() => setEditing(false)}>
          <CustomerForm
            card={customer}
            onSaved={() => {
              setEditing(false);
              setVersion((v) => v + 1);
              onChanged();
            }}
            onCancel={() => setEditing(false)}
          />
        </Dialog>
      )}
    </aside>
  );
}
