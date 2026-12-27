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
