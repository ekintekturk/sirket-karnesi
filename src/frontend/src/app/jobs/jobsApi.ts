import { api } from '../../shared/api/client';
import type { components } from '../../shared/api/schema';
import { within } from '../quotes/pipelineApi';

type Schemas = components['schemas'];
export type JobPage = Schemas['JobPageResponse'];
export type JobRow = Schemas['JobRowResponse'];
export type JobDetail = Schemas['JobDetailResponse'];
export type TemplateRequest = Schemas['TemplateRequest'];
export type OpenJobRequest = Schemas['OpenJobRequest'];
export type OpenJobFromQuoteRequest = Schemas['OpenJobFromQuoteRequest'];

export const listJobs = (responsible: string, page: number, signal: AbortSignal) =>
  within<JobPage>(signal, (s) =>
    api.GET('/api/jobs', {
      params: { query: { responsible: responsible || undefined, page } },
      signal: s,
    }),
  );

export const getJob = (id: string, signal: AbortSignal) =>
  within<JobDetail>(signal, (s) =>
    api.GET('/api/jobs/{id}', { params: { path: { id } }, signal: s }),
  );

/** Spec 0007: an opening's outcome; a conflict (409) means the quote already has a job (AC-1). */
export type OpenAnswer =
  { kind: 'ok'; id: string; number: string } | { kind: 'conflict' } | { kind: 'failed' };

async function opening(
  ask: () => Promise<{ data?: { id: string; number: string }; response: Response }>,
): Promise<OpenAnswer> {
  try {
    const { data, response } = await ask();
    if (response.ok && data) {
      return { kind: 'ok', id: data.id, number: data.number };
    }
    return response.status === 409 ? { kind: 'conflict' } : { kind: 'failed' };
  } catch {
    return { kind: 'failed' };
  }
}

export const openJobFromQuote = (quoteId: string, body: OpenJobFromQuoteRequest) =>
  opening(() => api.POST('/api/quotes/{id}/job', { params: { path: { id: quoteId } }, body }));

export const openJob = (body: OpenJobRequest) => opening(() => api.POST('/api/jobs', { body }));

// Spec 0008: collections and the job's state. A refusal (409) carries its code (plan 0008, L-2).
export type CollectionPreview = Schemas['CollectionPreviewResponse'];
export type RevenueLine = Schemas['RevenueLineResponse'];

export type JobAnswer =
  | { kind: 'ok'; data: JobDetail }
  | { kind: 'forbidden' }
  | { kind: 'notfound' }
  | { kind: 'failed' };

/** R11: a 404 is the not-found state, never the connection error. */
export async function readJob(id: string, signal: AbortSignal): Promise<JobAnswer> {
  const late = new AbortController();
  const timer = setTimeout(() => late.abort(), 10_000);
  try {
    const { data, response } = await api.GET('/api/jobs/{id}', {
      params: { path: { id } },
      signal: AbortSignal.any([signal, late.signal]),
    });
    if (response.status === 403) {
      return { kind: 'forbidden' };
    }
    if (response.status === 404) {
      return { kind: 'notfound' };
    }
    return response.ok && data ? { kind: 'ok', data } : { kind: 'failed' };
  } catch {
    return { kind: 'failed' };
  } finally {
    clearTimeout(timer);
  }
}

export type ActionAnswer =
  | { kind: 'ok'; version: number }
  | { kind: 'refused'; code: string }
  | { kind: 'invalid'; reasons: Record<string, string> }
  | { kind: 'failed' };

/** "date: not after today; amount: too early" → { date: 'not after today', amount: 'too early' }. */
function reasons(detail: unknown): Record<string, string> {
  const found: Record<string, string> = {};
  for (const part of typeof detail === 'string' ? detail.split(';') : []) {
    const [field, ...why] = part.split(':');
    if (field && why.length > 0) {
      found[field.trim()] = why.join(':').trim();
    }
  }
  return found;
}

/** Every call of the job detail gives up after ten seconds, as reads do (review 0008, L-4). */
async function limited<T>(signal: AbortSignal | undefined, ask: (s: AbortSignal) => Promise<T>) {
  const late = new AbortController();
  const timer = setTimeout(() => late.abort(), 10_000);
  try {
    return await ask(signal ? AbortSignal.any([signal, late.signal]) : late.signal);
  } finally {
    clearTimeout(timer);
  }
}

async function acting(
  ask: (
    signal: AbortSignal,
  ) => Promise<{ data?: { version: number | string }; error?: unknown; response: Response }>,
): Promise<ActionAnswer> {
  try {
    const { data, error, response } = await limited(undefined, ask);
    if (response.ok && data) {
      return { kind: 'ok', version: Number(data.version) };
    }
    const problem = (error ?? {}) as { code?: unknown; detail?: unknown };
    if (response.status === 409) {
      return {
        kind: 'refused',
        code: typeof problem.code === 'string' ? problem.code : 'state_changed',
      };
    }
    if (response.status === 400) {
      return { kind: 'invalid', reasons: reasons(problem.detail) };
    }
    return { kind: 'failed' };
  } catch {
    return { kind: 'failed' };
  }
}

export interface CollectBody {
  date: string;
  amount: string;
  note: string | null;
  version: number;
}

export const collectLine = (jobId: string, lineId: string, body: CollectBody) =>
  acting((signal) =>
    api.POST('/api/jobs/{id}/lines/{lineId}/collection', {
      params: { path: { id: jobId, lineId } },
      body,
      signal,
    }),
  );

export const undoCollection = (jobId: string, lineId: string, version: number) =>
  acting((signal) =>
    api.DELETE('/api/jobs/{id}/lines/{lineId}/collection', {
      params: { path: { id: jobId, lineId }, query: { version } },
      signal,
    }),
  );

export const completeJob = (jobId: string, version: number) =>
  acting((signal) =>
    api.POST('/api/jobs/{id}/complete', {
      params: { path: { id: jobId } },
      body: { version },
      signal,
    }),
  );

export const cancelJob = (jobId: string, version: number) =>
  acting((signal) =>
    api.POST('/api/jobs/{id}/cancel', {
      params: { path: { id: jobId } },
      body: { version },
      signal,
    }),
  );

/** The service computes the preview (the screen computes no money); null when the input is not valid. */
export async function previewCollection(
  jobId: string,
  lineId: string,
  amount: string,
  date: string,
  signal: AbortSignal,
): Promise<CollectionPreview | null> {
  try {
    const { data, response } = await limited(signal, (s) =>
      api.GET('/api/jobs/{id}/lines/{lineId}/collection/preview', {
        params: { path: { id: jobId, lineId }, query: { amount, date } },
        signal: s,
      }),
    );
    return response.ok && data ? data : null;
  } catch {
    return null;
  }
}
