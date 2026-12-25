import { useEffect, useState } from 'react';
import { api } from '../../shared/api/client';
import { fullAmount, shortDate } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { CustomerForm } from './CustomerForm';
import { Dialog } from './Dialog';
import { type Person, type QuoteDetail as Detail, amountOf, getQuote } from './pipelineApi';

const text = strings.quotes.detail;

/** The selected quote: revisions, customer card and the actions the user may take (R5, R6). */
export function QuoteDetail({
  id,
  role,
  people,
  onChanged,
}: {
  id: string;
  role: string;
  people: Person[];
  onChanged: () => void;
}) {
  const [answered, setAnswered] = useState<{ key: string; detail: Detail | null } | null>(null);
  // Tied to the quote it happened on, so the next selection starts clean (review 0005, L-4).
  const [handOverFailed, setHandOverFailed] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const [handTo, setHandTo] = useState('');
  const [version, setVersion] = useState(0);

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

  const { quote, customer, revisions } = detail;
  const last = revisions.length - 1;
  return (
    <aside className="panel detail" aria-labelledby="secili-teklif">
      <h2 id="secili-teklif" className="detail-label">
        {text.title}
      </h2>
      <p className="detail-number">
        {quote.number} · R{quote.currentRevision}
      </p>
      <h3>{quote.title}</h3>
      <p className="detail-amount">{fullAmount(amountOf(quote.amount))}</p>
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
      {role === 'Owner' && (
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
