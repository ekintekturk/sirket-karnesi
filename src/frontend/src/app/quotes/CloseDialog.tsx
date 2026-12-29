import { type FormEvent, useState } from 'react';
import { strings } from '../../shared/strings.tr';
import { Dialog } from '../../shared/ui/Dialog';
import { type ActionAnswer, type QuoteDetail, closeQuote } from './pipelineApi';

const text = strings.quotes.closing;
const NOTE_MAX = 500;

/** Spec 0006, R2, R3: the final result; a draft only as abandoned (Close board). */
export function CloseDialog({
  detail,
  onDone,
  onClose,
}: {
  detail: QuoteDetail;
  /** The outcome goes along, so a won quote can go on to the job dialog (spec 0007, R1). */
  onDone: (answer: ActionAnswer, outcome: string) => void;
  onClose: () => void;
}) {
  const { quote } = detail;
  const outcomes = quote.state === 'Draft' ? ['Abandoned'] : ['Won', 'Lost', 'Abandoned'];
  const [outcome, setOutcome] = useState(outcomes[0] ?? 'Abandoned');
  const [reason, setReason] = useState('');
  const [note, setNote] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saving, setSaving] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    const found: Record<string, string> = {};
    if (outcome === 'Lost' && !reason) {
      found.reason = text.reasonMissing;
    }
    if (note.trim().length > NOTE_MAX) {
      found.note = text.noteTooLong;
    }
    setErrors(found);
    if (Object.keys(found).length > 0) {
      return;
    }
    setSaving(true);
    const answer = await closeQuote(
      quote.id,
      outcome,
      outcome === 'Lost' ? reason : null,
      note,
      Number(detail.version),
    );
    setSaving(false);
    onDone(answer, outcome);
  }

  const hints: Record<string, string> = { Won: text.wonHint, Abandoned: text.abandonedHint };
  return (
    <Dialog title={text.title} onClose={onClose}>
      <form className="form" onSubmit={(e) => void submit(e)} noValidate>
        <p className="field-hint">
          {quote.number} · {quote.title}
        </p>
        <fieldset className="choices">
          <legend>{text.outcome}</legend>
          {outcomes.map((o) => (
            <label key={o} className="choice">
              <input
                type="radio"
                name="sonuc"
                value={o}
                checked={outcome === o}
                onChange={() => setOutcome(o)}
              />
              <span>
                {strings.quotes.outcomes[o]}
                {hints[o] && <span className="field-hint"> — {hints[o]}</span>}
              </span>
            </label>
          ))}
        </fieldset>
        {outcome === 'Lost' && (
          <fieldset
            className="choices"
            aria-invalid={Boolean(errors.reason)}
            aria-describedby={errors.reason ? 'neden-hata' : undefined}
          >
            <legend>{text.reason}</legend>
            {Object.entries(strings.quotes.reasons).map(([code, label]) => (
              <label key={code} className="choice">
                <input
                  type="radio"
                  name="neden"
                  value={code}
                  checked={reason === code}
                  onChange={() => setReason(code)}
                />
                <span>{label}</span>
              </label>
            ))}
            {errors.reason && (
              <span id="neden-hata" role="alert" className="field-error">
                {errors.reason}
              </span>
            )}
          </fieldset>
        )}
        <div className="field">
          <label htmlFor="sonuc-not">{text.note}</label>
          <textarea
            id="sonuc-not"
            value={note}
            placeholder={text.notePlaceholder}
            aria-invalid={Boolean(errors.note)}
            aria-describedby={errors.note ? 'sonuc-not-hata' : undefined}
            onChange={(e) => setNote(e.target.value)}
          />
          {errors.note && (
            <span id="sonuc-not-hata" role="alert" className="field-error">
              {errors.note}
            </span>
          )}
        </div>
        <p className="notice notice-error">{text.warning}</p>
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
