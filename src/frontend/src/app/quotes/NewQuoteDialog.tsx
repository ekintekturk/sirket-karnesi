import { type FormEvent, useState } from 'react';
import { api } from '../../shared/api/client';
import { strings } from '../../shared/strings.tr';
import { CustomerForm } from './CustomerForm';
import { CustomerPicker } from './CustomerPicker';
import { Dialog } from '../../shared/ui/Dialog';
import { Field } from '../../shared/ui/Field';
import { parseAmount, quoteErrors } from './fields';
import type { CustomerCard, Person } from './pipelineApi';

const text = strings.quotes.form;

/**
 * "Yeni Teklif" (spec 0005, R1, R3). A salesperson has no responsible field: the service makes them
 * the responsible person. The owner may pick any Owner or Sales user; the default is the owner.
 */
export function NewQuoteDialog({
  role,
  people,
  onOpened,
  onClose,
}: {
  role: string;
  people: Person[];
  onOpened: (id: string) => void;
  onClose: () => void;
}) {
  const [customer, setCustomer] = useState<CustomerCard | null>(null);
  const [creating, setCreating] = useState<string | null>(null);
  const [title, setTitle] = useState('');
  const [amount, setAmount] = useState('');
  const [responsible, setResponsible] = useState('');
  const [scopeNote, setScopeNote] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failed, setFailed] = useState(false);
  const [saving, setSaving] = useState(false);

  if (creating !== null) {
    return (
      // Its own key: a fresh dialog moves focus into the form (review 0005, M-1).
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

  async function submit(event: FormEvent) {
    event.preventDefault();
    const found = quoteErrors({ customerId: customer?.id ?? null, title, amount, scopeNote });
    setErrors(found);
    setFailed(false);
    if (Object.keys(found).length > 0 || !customer) {
      return;
    }
    setSaving(true);
    try {
      const { data } = await api.POST('/api/quotes', {
        body: {
          customerId: customer.id,
          title: title.trim(),
          amount: parseAmount(amount) ?? 0,
          scopeNote: scopeNote.trim() || null,
          responsibleUserId: role === 'Owner' && responsible ? responsible : null,
        },
      });
      if (data) {
        onOpened(data.id);
      } else {
        setFailed(true);
      }
    } catch {
      setFailed(true);
    } finally {
      setSaving(false);
    }
  }

  return (
    <Dialog key="quote" title={text.title} onClose={onClose}>
      <form className="form" onSubmit={submit} noValidate>
        <Field id="teklif-musteri" label={text.customer} error={errors.customer}>
          {(props) =>
            customer ? (
              <div className="picked">
                <input {...props} readOnly value={customer.name} />
                <button type="button" className="secondary" onClick={() => setCustomer(null)}>
                  {text.changeCustomer}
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
        <Field id="teklif-baslik" label={text.quoteTitle} error={errors.title}>
          {(props) => <input {...props} value={title} onChange={(e) => setTitle(e.target.value)} />}
        </Field>
        <Field id="teklif-tutar" label={text.amount} error={errors.amount}>
          {(props) => (
            <input
              {...props}
              inputMode="numeric"
              placeholder={text.amountPlaceholder}
              value={amount}
              onChange={(e) => setAmount(e.target.value)}
            />
          )}
        </Field>
        {role === 'Owner' && (
          <Field id="teklif-sorumlu" label={text.responsible}>
            {(props) => (
              <select
                {...props}
                value={responsible}
                onChange={(e) => setResponsible(e.target.value)}
              >
                <option value="">{text.responsibleHint}</option>
                {people.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.name}
                  </option>
                ))}
              </select>
            )}
          </Field>
        )}
        <Field id="teklif-kapsam" label={text.scopeNote} error={errors.scopeNote}>
          {(props) => (
            <textarea
              {...props}
              rows={3}
              value={scopeNote}
              onChange={(e) => setScopeNote(e.target.value)}
            />
          )}
        </Field>
        {failed && (
          <p role="alert" className="notice notice-error">
            {text.errors.saveFailed}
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
