import { type FormEvent, useState } from 'react';
import { exactAmount, fullAmount } from '../../shared/money';
import { strings } from '../../shared/strings.tr';
import { CustomerForm } from '../quotes/CustomerForm';
import { CustomerPicker } from '../quotes/CustomerPicker';
import { Dialog } from '../../shared/ui/Dialog';
import { Field } from '../../shared/ui/Field';
import { MAX_AMOUNT, parseAmount } from '../quotes/fields';
import type { CustomerCard, Person } from '../quotes/pipelineApi';
import { periodLabel } from '../Scorecard';
import {
  MAX_INSTALLMENTS,
  MAX_MONTHS,
  type Month,
  type Template,
  allocate,
  contractOf,
  monthsBetween,
  plus,
} from './allocation';
import { openJob, openJobFromQuote } from './jobsApi';

const text = strings.jobs.dialog;
const TITLE_MAX = 200;
const BACK = 12;
const AHEAD = 24;

/** Where the job comes from: a won quote (R1) or nothing (R2). */
export type JobSource =
  | {
      kind: 'quote';
      quoteId: string;
      number: string;
      revision: number;
      amount: number;
      title: string;
      customerName: string;
    }
  | { kind: 'direct'; people: Person[] };

const keyOf = (m: Month) => `${m.year}-${m.month}`;
const monthOf = (key: string): Month => {
  const [year, month] = key.split('-').map(Number);
  return { year: year ?? 0, month: month ?? 1 };
};

/**
 * "İş aç" and "Yeni İş" (spec 0007, R1, R2, R4): title, start month, template and a preview of the
 * lines that follows every change. The service checks everything again.
 */
export function OpenJobDialog({
  source,
  current,
  onOpened,
  onClose,
}: {
  source: JobSource;
  current: Month;
  onOpened: (id: string) => void;
  onClose: () => void;
}) {
  const direct = source.kind === 'direct';
  const [customer, setCustomer] = useState<CustomerCard | null>(null);
  const [creating, setCreating] = useState<string | null>(null);
  const [title, setTitle] = useState(source.kind === 'quote' ? source.title : '');
  const [responsible, setResponsible] = useState('');
  const [amount, setAmount] = useState('');
  const [start, setStart] = useState(keyOf(current));
  const [kind, setKind] = useState<Template['kind']>(direct ? 'OneOff' : 'EqualInstallments');
  const [installments, setInstallments] = useState('3');
  const [monthly, setMonthly] = useState('');
  const [end, setEnd] = useState(keyOf(plus(current, 5)));
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [refusal, setRefusal] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  if (creating !== null) {
    return (
      <Dialog
        key="customer"
        title={strings.quotes.customer.newTitle}
        onClose={() => setCreating(null)}
      >
        <CustomerForm
          initialName={creating}
          onSaved={(card) => {
            setCustomer(card);
            setCreating(null);
          }}
          onCancel={() => setCreating(null)}
        />
      </Dialog>
    );
  }

  const startMonth = monthOf(start);
  const starts = Array.from({ length: BACK + AHEAD + 1 }, (_, i) => plus(current, i - BACK));
  const ends = Array.from({ length: MAX_MONTHS + BACK }, (_, i) => plus(startMonth, i - BACK));
  const template: Template =
    kind === 'OneOff'
      ? { kind }
      : kind === 'EqualInstallments'
        ? { kind, installments: Number(installments) }
        : { kind, monthlyAmount: parseAmount(monthly) ?? 0, end: monthOf(end) };
  const given = source.kind === 'quote' ? source.amount : (parseAmount(amount) ?? 0);
  const contract = contractOf(given, startMonth, template);
  const lines = allocate(contract, startMonth, template);

  function check(): Record<string, string> {
    const e = text.errors;
    const found: Record<string, string> = {};
    if (direct && !customer) {
      found.customer = e.customer;
    }
    if (!title.trim() || title.trim().length > TITLE_MAX) {
      found.title = e.title;
    }
    if (direct && !responsible) {
      found.responsible = e.responsible;
    }
    if (direct && kind !== 'MonthlyRecurring') {
      const value = parseAmount(amount);
      if (value === null || value <= 0 || !Number.isInteger(value) || value > MAX_AMOUNT) {
        found.amount = e.amount;
      }
    }
    if (kind === 'EqualInstallments') {
      const n = Number(installments);
      if (!Number.isInteger(n) || n < 2 || n > MAX_INSTALLMENTS) {
        found.installments = e.installments;
      } else if (!found.amount && lines === null) {
        found.installments = e.split;
      }
    }
    if (kind === 'MonthlyRecurring') {
      const value = parseAmount(monthly);
      const months = monthsBetween(startMonth, monthOf(end));
      if (value === null || value <= 0 || !Number.isInteger(value)) {
        found.monthly = e.monthlyAmount;
      } else if (months < 1) {
        found.end = e.endBeforeStart;
      } else if (months > MAX_MONTHS) {
        found.end = e.tooManyMonths;
      } else if (value * months > MAX_AMOUNT) {
        found.monthly = e.overLimit;
      }
    }
    return found;
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    const found = check();
    setErrors(found);
    setRefusal(null);
    if (Object.keys(found).length > 0) {
      return;
    }
    const sent = {
      kind,
      installments: kind === 'EqualInstallments' ? Number(installments) : null,
      monthlyAmount: kind === 'MonthlyRecurring' ? (parseAmount(monthly) ?? 0) : null,
      endYear: kind === 'MonthlyRecurring' ? monthOf(end).year : null,
      endMonth: kind === 'MonthlyRecurring' ? monthOf(end).month : null,
    };
    setSaving(true);
    const answer =
      source.kind === 'quote'
        ? await openJobFromQuote(source.quoteId, {
            title: title.trim(),
            startYear: startMonth.year,
            startMonth: startMonth.month,
            template: sent,
          })
        : await openJob({
            customerId: customer?.id ?? '',
            title: title.trim(),
            amount: kind === 'MonthlyRecurring' ? 0 : (parseAmount(amount) ?? 0),
            responsibleUserId: responsible,
            startYear: startMonth.year,
            startMonth: startMonth.month,
            template: sent,
          });
    setSaving(false);
    if (answer.kind === 'ok') {
      onOpened(answer.id);
      return;
    }
    setRefusal(answer.kind === 'conflict' ? text.errors.alreadyOpened : text.errors.failed);
  }

  const kinds: Template['kind'][] = direct
    ? ['OneOff', 'EqualInstallments', 'MonthlyRecurring']
    : ['OneOff', 'EqualInstallments'];
  return (
    <Dialog key="job" title={direct ? text.directTitle : text.title} onClose={onClose}>
      <form className="form" onSubmit={(e) => void submit(e)} noValidate>
        {source.kind === 'quote' && (
          <>
            <p className="field-hint">
              {text.quoteLine(source.number, source.customerName, source.revision)}
            </p>
            <div className="field">
              <span className="field-label">{text.contract}</span>
              <strong>{fullAmount(source.amount)}</strong>
              <span className="field-hint">{text.contractHint}</span>
            </div>
          </>
        )}
        {direct && (
          <Field
            id="is-musteri"
            label={text.customer}
            hint={text.customerHint}
            error={errors.customer}
          >
            {(props) =>
              customer ? (
                <div className="picked">
                  <input {...props} readOnly value={customer.name} />
                  <button type="button" className="secondary" onClick={() => setCustomer(null)}>
                    {strings.quotes.form.changeCustomer}
                  </button>
                </div>
              ) : (
                <CustomerPicker
                  inputProps={props}
                  canCreate
                  onPick={setCustomer}
                  onCreate={setCreating}
                />
              )
            }
          </Field>
        )}
        <Field id="is-baslik" label={text.jobTitle} error={errors.title}>
          {(props) => <input {...props} value={title} onChange={(e) => setTitle(e.target.value)} />}
        </Field>
        {direct && (
          <Field id="is-sorumlu" label={text.responsible} error={errors.responsible}>
            {(props) => (
              <select
                {...props}
                value={responsible}
                onChange={(e) => setResponsible(e.target.value)}
              >
                <option value="">{text.responsibleHint}</option>
                {source.people.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.name}
                  </option>
                ))}
              </select>
            )}
          </Field>
        )}
        {direct && kind !== 'MonthlyRecurring' && (
          <Field id="is-tutar" label={text.amount} error={errors.amount}>
            {(props) => (
              <input
                {...props}
                inputMode="numeric"
                placeholder={strings.quotes.form.amountPlaceholder}
                value={amount}
                onChange={(e) => setAmount(e.target.value)}
              />
            )}
          </Field>
        )}
        <Field id="is-baslangic" label={text.start}>
          {(props) => (
            <select {...props} value={start} onChange={(e) => setStart(e.target.value)}>
              {starts.map((m) => (
                <option key={keyOf(m)} value={keyOf(m)}>
                  {periodLabel(m.year, m.month)}
                </option>
              ))}
            </select>
          )}
        </Field>
        <fieldset className="choices">
          <legend>{text.template}</legend>
          {kinds.map((k) => (
            <label key={k} className="choice">
              <input
                type="radio"
                name="sablon"
                value={k}
                checked={kind === k}
                onChange={() => setKind(k)}
              />
              <span>
                {strings.jobs.templates[k]}
                <span className="field-hint"> — {text.hints[k]}</span>
              </span>
            </label>
          ))}
        </fieldset>
        {kind === 'EqualInstallments' && (
          <Field id="is-taksit" label={text.installments} error={errors.installments}>
            {(props) => (
              <input
                {...props}
                inputMode="numeric"
                value={installments}
                onChange={(e) => setInstallments(e.target.value)}
              />
            )}
          </Field>
        )}
        {kind === 'MonthlyRecurring' && (
          <>
            <Field id="is-aylik" label={text.monthlyAmount} error={errors.monthly}>
              {(props) => (
                <input
                  {...props}
                  inputMode="numeric"
                  value={monthly}
                  onChange={(e) => setMonthly(e.target.value)}
                />
              )}
            </Field>
            <Field id="is-bitis" label={text.end} hint={text.monthlyContract} error={errors.end}>
              {(props) => (
                <select {...props} value={end} onChange={(e) => setEnd(e.target.value)}>
                  {ends.map((m) => (
                    <option key={keyOf(m)} value={keyOf(m)}>
                      {periodLabel(m.year, m.month)}
                    </option>
                  ))}
                </select>
              )}
            </Field>
          </>
        )}
        <section className="preview" aria-labelledby="onizleme">
          <h3 id="onizleme">{text.preview}</h3>
          {lines ? (
            <table>
              <caption className="visually-hidden">{text.previewCaption}</caption>
              <thead>
                <tr>
                  <th scope="col">{strings.jobs.detail.period}</th>
                  <th scope="col" className="num">
                    {strings.jobs.detail.planned}
                  </th>
                </tr>
              </thead>
              <tbody>
                {lines.map((line) => (
                  <tr key={keyOf(line.month)}>
                    <th scope="row">{periodLabel(line.month.year, line.month.month)}</th>
                    <td className="num">{exactAmount(line.amount)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr>
                  <th scope="row">{text.total}</th>
                  <td className="num">{exactAmount(contract)}</td>
                </tr>
              </tfoot>
            </table>
          ) : (
            <p className="field-hint">{text.previewEmpty}</p>
          )}
        </section>
        {refusal && (
          <p role="alert" className="notice notice-error">
            {refusal}
          </p>
        )}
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
