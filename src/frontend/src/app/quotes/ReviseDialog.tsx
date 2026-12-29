import { type FormEvent, useState } from 'react';
import { fullAmount } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { Dialog } from '../../shared/ui/Dialog';
import { Field } from '../../shared/ui/Field';
import { parseAmount, revisionErrors } from './fields';
import { type ActionAnswer, type QuoteDetail, amountOf, reviseQuote } from './pipelineApi';

const text = strings.quotes.revise;

/** Spec 0006, R1: a new revision; the earlier ones stay as they are (Revise board). */
export function ReviseDialog({
  detail,
  onDone,
  onClose,
}: {
  detail: QuoteDetail;
  onDone: (answer: ActionAnswer) => void;
  onClose: () => void;
}) {
  const { quote, revisions } = detail;
  const latest = revisions[revisions.length - 1];
  const [amount, setAmount] = useState('');
  const [scopeNote, setScopeNote] = useState(latest?.scopeNote ?? '');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saving, setSaving] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    const found = revisionErrors({
      amount,
      scopeNote,
      latestAmount: amountOf(latest?.amount ?? 0),
      latestNote: latest?.scopeNote ?? '',
    });
    setErrors(found);
    if (Object.keys(found).length > 0) {
      return;
    }
    setSaving(true);
    const answer = await reviseQuote(
      quote.id,
      parseAmount(amount) ?? 0,
      scopeNote,
      Number(detail.version),
    );
    setSaving(false);
    if (answer.kind === 'invalid') {
      setErrors({
        amount: answer.detail.includes('unchanged')
          ? text.unchanged
          : strings.quotes.form.errors.amountWhole,
      });
      return;
    }
    onDone(answer);
  }

  return (
    <Dialog title={text.title} onClose={onClose}>
      <form className="form" onSubmit={(e) => void submit(e)} noValidate>
        <p className="field-hint">
          {quote.number} · {quote.title} ·{' '}
          {text.now(
            Number(quote.currentRevision),
            fullAmount(amountOf(quote.amount)),
            strings.quotes.states[quote.state] ?? quote.state,
          )}
        </p>
        <Field id="revizyon-tutar" label={text.amount} error={errors.amount}>
          {(props) => (
            <input
              {...props}
              inputMode="numeric"
              value={amount}
              onChange={(e) => setAmount(e.target.value)}
            />
          )}
        </Field>
        <p className="field-hint">{text.number(Number(quote.currentRevision) + 1)}</p>
        <Field id="revizyon-not" label={text.scopeNote} error={errors.scopeNote}>
          {(props) => (
            <textarea {...props} value={scopeNote} onChange={(e) => setScopeNote(e.target.value)} />
          )}
        </Field>
        {quote.state !== 'Draft' && <p className="notice notice-warn">{text.sentNote}</p>}
        <div className="form-actions">
          <button type="button" className="secondary" onClick={onClose}>
            {text.cancel}
          </button>
          <button type="submit" className="primary" disabled={saving}>
            {text.submit}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
