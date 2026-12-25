import { useEffect, useId, useState } from 'react';
import { strings } from '../../shared/strings.tr';
import { type CustomerCard, findCustomers } from './pipelineApi';

const text = strings.quotes.form;

/** Find a card by any part of its name (at most 10), or ask to create one with the typed name (R3). */
export function CustomerPicker({
  inputProps,
  canCreate,
  onPick,
  onCreate,
}: {
  inputProps: { id: string; 'aria-invalid': boolean; 'aria-describedby'?: string };
  canCreate: boolean;
  onPick: (card: CustomerCard) => void;
  onCreate: (name: string) => void;
}) {
  const [term, setTerm] = useState('');
  const [found, setFound] = useState<{ term: string; cards: CustomerCard[] } | null>(null);
  const list = useId();

  useEffect(() => {
    const asked = term.trim();
    if (!asked) {
      return;
    }
    const leaving = new AbortController();
    const wait = setTimeout(() => {
      void findCustomers(asked, leaving.signal).then((answer) => {
        if (!leaving.signal.aborted) {
          setFound({ term: asked, cards: answer.kind === 'ok' ? answer.data : [] });
        }
      });
    }, 200);
    return () => {
      clearTimeout(wait);
      leaving.abort();
    };
  }, [term]);

  const open = term.trim().length > 0;
  const cards = found?.term === term.trim() ? found.cards : [];
  return (
    <div className="picker">
      <input
        {...inputProps}
        type="search"
        role="combobox"
        aria-expanded={open}
        aria-controls={list}
        aria-autocomplete="list"
        placeholder={text.customerSearch}
        value={term}
        onChange={(e) => setTerm(e.target.value)}
        autoComplete="off"
      />
      {open && (
        <ul id={list} role="listbox" aria-label={text.suggestions} className="picker-list">
          {cards.map((card) => (
            <li key={card.id} role="option" aria-selected="false">
              <button type="button" onClick={() => onPick(card)}>
                {card.name}
                {card.tags.length > 0 && (
                  <span className="picker-tags"> · {card.tags.join(', ')}</span>
                )}
              </button>
            </li>
          ))}
          {canCreate && (
            <li role="option" aria-selected="false">
              <button type="button" className="picker-create" onClick={() => onCreate(term.trim())}>
                {text.createCustomer(term.trim())}
              </button>
            </li>
          )}
        </ul>
      )}
    </div>
  );
}
