import { type FormEvent, useEffect, useState } from 'react';
import { exactAmount, longDate, shortDate } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { Dialog } from '../../shared/ui/Dialog';
import { Field } from '../../shared/ui/Field';
import { periodLabel } from '../Scorecard';
import {
  type CollectionPreview,
  type RevenueLine,
  collectLine,
  previewCollection,
} from './jobsApi';

const text = strings.jobs.detail;
const dialog = text.collectDialog;

/** Turkish dative after a year as it is read aloud: "2026'ya", "2027'ye", "2030'a", "2000'e". */
export function countsInto(year: number, month: number): string {
  const units = ["'a", "'e", "'ye", "'e", "'e", "'e", "'ya", "'ye", "'e", "'a"];
  const tens = ["'e", "'a", "'ye", "'a", "'a", "'ye", "'a", "'e", "'e", "'a"];
  const suffix = year % 10 !== 0 ? units[year % 10] : tens[Math.floor(year / 10) % 10];
  return `${periodLabel(year, month)}${suffix}`;
}

/** "27.12.2026" → "2026-12-27"; null when it is not a real day. */
export function isoDay(typed: string): string | null {
  const match = /^(\d{2})\.(\d{2})\.(\d{4})$/.exec(typed.trim());
  if (!match) {
    return null;
  }
  const [, day, month, year] = match;
  const date = new Date(Date.UTC(Number(year), Number(month) - 1, Number(day)));
  return date.getUTCDate() === Number(day) && date.getUTCMonth() === Number(month) - 1
    ? `${year}-${month}-${day}`
    : null;
}

/**
 * "220.000" or "33.333,33" → "220000" / "33333.33", the service's form; a text check only, the
 * screen computes no money (spec 0008, R1). Null when it is not a number.
 */
export function plainAmount(typed: string): string | null {
  const trimmed = typed.trim();
  // A dot only groups thousands ("1.100.000"); "100.5" is no amount, never ₺1.005 (review 0008, L-1).
  // The first group of a grouped amount never starts with 0: "0.500" is no amount (round 2, I-3).
  if (!/^(\d+|[1-9]\d{0,2}(\.\d{3})+)(,\d+)?$/.test(trimmed)) {
    return null;
  }
  return trimmed.replace(/\./g, '').replace(',', '.');
}

type Errors = Partial<Record<'date' | 'amount' | 'note', string>>;

/** The service's reasons (`field: reason`) in the screen's words. */
function fromService(reasons: Record<string, string>, line: RevenueLine, earliest: string): Errors {
  const errors = dialog.errors;
  const words: Record<string, string> = {
    'not after today': errors.future,
    'too early': errors.early(shortDate(earliest)),
    'above zero': errors.positive,
    'at most 2 decimals': errors.decimals,
    'at most the line amount': errors.overLine(exactAmount(Number(line.amount))),
    'too long': errors.note,
  };
  const found: Errors = {};
  for (const field of ['date', 'amount', 'note'] as const) {
    if (reasons[field]) {
      found[field] = words[reasons[field]] ?? reasons[field];
    }
  }
  return found;
}

function check(date: string, amount: string, note: string, today: string, earliest: string) {
  const errors: Errors = {};
  const day = isoDay(date);
  if (!day) {
    errors.date = dialog.errors.dateFormat;
  } else if (day > today) {
    errors.date = dialog.errors.future;
  } else if (day < earliest) {
    errors.date = dialog.errors.early(shortDate(earliest));
  }
  const plain = plainAmount(amount);
  if (!plain || /^[0.]+$/.test(plain)) {
    errors.amount = dialog.errors.positive;
  } else if ((plain.split('.')[1] ?? '').length > 2) {
    errors.amount = dialog.errors.decimals;
  }
  if (note.trim().length > 500) {
    errors.note = dialog.errors.note;
  }
  return { errors, day, plain };
}

/** Spec 0008, R1–R3 and the CollectDialog board: one line, in full or in part. */
export function CollectDialog({
  jobId,
  line,
  version,
  today,
  earliest,
  onDone,
  onRefused,
  onClose,
}: {
  jobId: string;
  line: RevenueLine;
  version: number;
  today: string;
  earliest: string;
  onDone: (message: string) => void;
  onRefused: (code: string) => void;
  onClose: () => void;
}) {
  const [date, setDate] = useState(shortDate(today));
  const [amount, setAmount] = useState(exactAmount(Number(line.amount)).replace('₺', ''));
  const [note, setNote] = useState('');
  const [shown, setShown] = useState<Errors>({});
  const [failed, setFailed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [preview, setPreview] = useState<{ key: string; value: CollectionPreview } | null>(null);

  const period = periodLabel(line.year, line.month);
  const { errors, day, plain } = check(date, amount, note, today, earliest);
  const previewKey = !errors.date && !errors.amount && day && plain ? `${plain}@${day}` : null;

  useEffect(() => {
    if (!previewKey || !day || !plain) {
      return;
    }
    const leaving = new AbortController();
    const timer = setTimeout(() => {
      void previewCollection(jobId, line.id, plain, day, leaving.signal).then((value) => {
        if (!leaving.signal.aborted && value) {
          setPreview({ key: previewKey, value });
        }
      });
    }, 300);
    return () => {
      clearTimeout(timer);
      leaving.abort();
    };
  }, [jobId, line.id, previewKey, day, plain]);

  const current = preview && preview.key === previewKey ? preview.value : null;
  const countsIn = current
    ? countsInto(Number(current.countsInYear), Number(current.countsInMonth))
    : null;

  async function submit(event: FormEvent) {
    event.preventDefault();
    setShown(errors);
    setFailed(false);
    if (Object.keys(errors).length > 0 || !day || !plain) {
      return;
    }
    setBusy(true);
    // The success text names the rest, which only the service computes: ask for it if the
    // debounced preview has not answered yet.
    const known =
      current ??
      (await previewCollection(jobId, line.id, plain, day, new AbortController().signal));
    const answer = await collectLine(jobId, line.id, {
      date: day,
      amount: plain,
      note: note.trim() === '' ? null : note.trim(),
      version,
    });
    setBusy(false);
    if (answer.kind === 'ok') {
      onDone(
        known && Number(known.rest) > 0
          ? text.done.partial(
              period,
              exactAmount(Number(known.collected)),
              longDate(day),
              exactAmount(Number(known.rest)),
            )
          : text.done.collected,
      );
    } else if (answer.kind === 'refused') {
      onRefused(answer.code);
    } else if (answer.kind === 'invalid') {
      setShown(fromService(answer.reasons, line, earliest));
    } else {
      setFailed(true);
    }
  }

  const state = line.overdue ? text.overdue : text.pending;
  return (
    <Dialog title={dialog.title} onClose={onClose}>
      <p className="dialog-subtitle">
        {dialog.subtitle(period, exactAmount(Number(line.amount)), state)}
      </p>
      <form className="form" onSubmit={(e) => void submit(e)} noValidate>
        <Field
          id="tahsilat-tarihi"
          label={dialog.date}
          hint={dialog.dateHint(shortDate(earliest))}
          error={shown.date}
        >
          {(props) => (
            <input
              {...props}
              inputMode="numeric"
              placeholder="GG.AA.YYYY"
              value={date}
              onChange={(e) => setDate(e.target.value)}
            />
          )}
        </Field>
        <Field
          id="tahsilat-tutari"
          label={dialog.amount}
          hint={dialog.amountHint}
          error={shown.amount}
        >
          {(props) => (
            <input
              {...props}
              inputMode="decimal"
              value={amount}
              onChange={(e) => setAmount(e.target.value)}
            />
          )}
        </Field>
        <Field id="tahsilat-notu" label={dialog.note} hint={dialog.noteHint} error={shown.note}>
          {(props) => (
            <textarea {...props} rows={3} value={note} onChange={(e) => setNote(e.target.value)} />
          )}
        </Field>
        {/* Always rendered, only its text changes, so a screen reader announces it (review 0008, L-2). */}
        <div role="status" className="status-region">
          {current && countsIn && (
            <p className="notice notice-info">
              {Number(current.rest) > 0
                ? dialog.partial(
                    exactAmount(Number(current.collected)),
                    exactAmount(Number(current.rest)),
                    period,
                    countsIn,
                  )
                : dialog.full(exactAmount(Number(current.collected)), countsIn)}
            </p>
          )}
        </div>
        {failed && (
          <p role="alert" className="notice notice-error">
            {text.refused.failed}
          </p>
        )}
        <div className="form-actions">
          <button type="button" className="secondary" onClick={onClose}>
            {strings.ui.cancel}
          </button>
          <button type="submit" className="primary" disabled={busy}>
            {busy ? strings.ui.working : dialog.save}
          </button>
        </div>
      </form>
    </Dialog>
  );
}
