import { type FormEvent, useState } from 'react';
import { api } from '../../shared/api/client';
import { strings } from '../../shared/strings.tr';
import { Field } from './Field';
import { customerErrors, splitTags } from './fields';
import type { CustomerCard } from './pipelineApi';

const text = strings.quotes.customer;

/**
 * Create a card in place, or edit one (spec 0005, R3, AC-3). A name taken in this organization is
 * refused by the service with the existing card, which the form offers instead.
 */
export function CustomerForm({
  card,
  initialName = '',
  onSaved,
  onCancel,
}: {
  card?: CustomerCard;
  initialName?: string;
  onSaved: (card: CustomerCard) => void;
  onCancel: () => void;
}) {
  const [name, setName] = useState(card?.name ?? initialName);
  const [contact, setContact] = useState(card?.contact ?? '');
  const [tags, setTags] = useState((card?.tags ?? []).join(', '));
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [existing, setExisting] = useState<CustomerCard | null>(null);
  const [failed, setFailed] = useState(false);
  const [saving, setSaving] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    const found = customerErrors({ name, contact, tags });
    setErrors(found);
    setExisting(null);
    setFailed(false);
    if (Object.keys(found).length > 0) {
      return;
    }
    setSaving(true);
    const body = { name: name.trim(), contact: contact.trim() || null, tags: splitTags(tags) };
    try {
      const { data, error, response } = card
        ? await api.PUT('/api/customers/{id}', { params: { path: { id: card.id } }, body })
        : await api.POST('/api/customers', { body });
      if (response.status === 409) {
        setErrors({ name: text.duplicate });
        setExisting((error as CustomerCard | undefined)?.id ? (error as CustomerCard) : null);
      } else if (data) {
        onSaved(data);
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
    <form className="form" onSubmit={submit} noValidate>
      <Field id="musteri-unvan" label={text.name} error={errors.name}>
        {(props) => (
          <input
            {...props}
            value={name}
            onChange={(e) => setName(e.target.value)}
            autoComplete="off"
          />
        )}
      </Field>
      {existing && (
        <p className="field-offer">
          <button type="button" className="secondary" onClick={() => onSaved(existing)}>
            {text.useExisting}: {existing.name}
          </button>
        </p>
      )}
      <Field id="musteri-iletisim" label={text.contact} error={errors.contact}>
        {(props) => (
          <input {...props} value={contact} onChange={(e) => setContact(e.target.value)} />
        )}
      </Field>
      <Field id="musteri-etiket" label={text.tags} hint={text.tagsHint} error={errors.tags}>
        {(props) => <input {...props} value={tags} onChange={(e) => setTags(e.target.value)} />}
      </Field>
      {failed && (
        <p role="alert" className="notice notice-error">
          {text.errors.saveFailed}
        </p>
      )}
      <div className="form-actions">
        <button type="button" className="secondary" onClick={onCancel}>
          {text.cancel}
        </button>
        <button type="submit" className="primary" disabled={saving}>
          {card ? text.save : text.create}
        </button>
      </div>
    </form>
  );
}
