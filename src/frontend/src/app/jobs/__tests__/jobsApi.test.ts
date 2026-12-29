import { delay, http } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { completeJob, previewCollection } from '../jobsApi';

const server = setupServer();
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  server.resetHandlers();
  vi.useRealTimers();
});
afterAll(() => server.close());

/** Settles to its value, or to 'pending' while the call still waits. */
const settled = <T>(call: Promise<T>) => Promise.race([call, Promise.resolve('pending' as const)]);

describe('job calls give up after ten seconds (spec 0008, Constraints; review 0008, L-4)', () => {
  it('reports an action that never answers as failed', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    server.use(http.post('*/api/jobs/:id/complete', () => delay('infinite')));
    const call = completeJob('j-1', 3);

    await vi.advanceTimersByTimeAsync(9_000);
    expect(await settled(call)).toBe('pending');
    await vi.advanceTimersByTimeAsync(1_500);
    expect(await call).toEqual({ kind: 'failed' });
  });

  it('drops a preview that never answers', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    server.use(
      http.get('*/api/jobs/:id/lines/:lineId/collection/preview', () => delay('infinite')),
    );
    const call = previewCollection('j-1', 'l-1', '100', '2026-12-27', new AbortController().signal);

    await vi.advanceTimersByTimeAsync(9_000);
    expect(await settled(call)).toBe('pending');
    await vi.advanceTimersByTimeAsync(1_500);
    expect(await call).toBeNull();
  });
});
