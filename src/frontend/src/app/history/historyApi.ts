import { api } from '../../shared/api/client';
import type { components } from '../../shared/api/schema';
import { type Answer, within } from '../quotes/pipelineApi';

type Schemas = components['schemas'];
export type HistoryPage = Schemas['HistoryResponse'];
export type HistoryEntry = Schemas['HistoryEntryResponse'];

/** Spec 0012: whose history — a job's or a quote's. */
export type Subject = 'job' | 'quote';

/** Newest first, 50 at a time; the next page is the one before the last entry shown (R6, G2). */
export const readHistory = (
  subject: Subject,
  id: string,
  before: string | undefined,
  signal: AbortSignal,
): Promise<Answer<HistoryPage>> =>
  within<HistoryPage>(signal, (s) =>
    subject === 'job'
      ? api.GET('/api/jobs/{id}/history', {
          params: { path: { id }, query: { before } },
          signal: s,
        })
      : api.GET('/api/quotes/{id}/history', {
          params: { path: { id }, query: { before } },
          signal: s,
        }),
  );
