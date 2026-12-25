import { api } from '../../shared/api/client';
import type { components } from '../../shared/api/schema';

type Schemas = components['schemas'];
export type QuotePage = Schemas['QuotePageResponse'];
export type QuoteRow = Schemas['QuoteRowResponse'];
export type QuoteDetail = Schemas['QuoteDetailResponse'];
export type CustomerCard = Schemas['CustomerResponse'];
export type Person = Schemas['PersonResponse'];

/** What a page needs from an answer: the data, a refusal (403) or any failure. */
export type Answer<T> = { kind: 'ok'; data: T } | { kind: 'forbidden' } | { kind: 'failed' };

const TIMEOUT_MS = 10_000;

/** Every request waits at most 10 seconds (spec 0005, constraints; as 0001). */
export async function within<T>(
  signal: AbortSignal,
  ask: (signal: AbortSignal) => Promise<{ data?: T; response: Response }>,
): Promise<Answer<T>> {
  const late = new AbortController();
  const timer = setTimeout(() => late.abort(), TIMEOUT_MS);
  try {
    const { data, response } = await ask(AbortSignal.any([signal, late.signal]));
    if (response.status === 403) {
      return { kind: 'forbidden' };
    }
    return response.ok && data !== undefined ? { kind: 'ok', data } : { kind: 'failed' };
  } catch {
    return { kind: 'failed' };
  } finally {
    clearTimeout(timer);
  }
}

export interface Filters {
  state: string;
  period: string;
  responsible: string;
  page: number;
}

export const listQuotes = (filters: Filters, signal: AbortSignal) =>
  within<QuotePage>(signal, (s) =>
    api.GET('/api/quotes', {
      params: {
        query: {
          state: filters.state,
          period: filters.period,
          responsible: filters.responsible || undefined,
          page: filters.state === 'open' ? undefined : filters.page,
        },
      },
      signal: s,
    }),
  );

export const getQuote = (id: string, signal: AbortSignal) =>
  within<QuoteDetail>(signal, (s) =>
    api.GET('/api/quotes/{id}', { params: { path: { id } }, signal: s }),
  );

export const listResponsibles = (signal: AbortSignal) =>
  within<Person[]>(signal, (s) => api.GET('/api/quotes/responsibles', { signal: s }));

export const findCustomers = (search: string, signal: AbortSignal) =>
  within<CustomerCard[]>(signal, (s) =>
    api.GET('/api/customers', { params: { query: { search } }, signal: s }),
  );

export const amountOf = (value: number | string) => Number(value);

/** Spec 0006: an action's outcome; a conflict (409) means the quote changed or is closed. */
export type ActionAnswer =
  { kind: 'ok' } | { kind: 'conflict' } | { kind: 'invalid'; detail: string } | { kind: 'failed' };

async function act(
  ask: () => Promise<{ response: Response; error?: unknown }>,
): Promise<ActionAnswer> {
  try {
    const { response, error } = await ask();
    if (response.ok) {
      return { kind: 'ok' };
    }
    if (response.status === 409) {
      return { kind: 'conflict' };
    }
    if (response.status === 400) {
      const detail = (error as { detail?: string } | undefined)?.detail ?? '';
      return { kind: 'invalid', detail };
    }
  } catch {
    // the network failed
  }
  return { kind: 'failed' };
}

export const reviseQuote = (id: string, amount: number, scopeNote: string, version: number) =>
  act(() =>
    api.POST('/api/quotes/{id}/revisions', {
      params: { path: { id } },
      body: { amount, scopeNote: scopeNote.trim() || null, version },
    }),
  );

export const sendQuote = (id: string, version: number) =>
  act(() => api.POST('/api/quotes/{id}/send', { params: { path: { id } }, body: { version } }));

export const closeQuote = (
  id: string,
  outcome: string,
  reason: string | null,
  note: string,
  version: number,
) =>
  act(() =>
    api.POST('/api/quotes/{id}/close', {
      params: { path: { id } },
      body: { outcome, reason, note: note.trim() || null, version },
    }),
  );
