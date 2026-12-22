import { delay, http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { api } from '../../../shared/api/client';
import { session } from '../session';

const server = setupServer();

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  server.resetHandlers();
  session.reset();
  vi.unstubAllGlobals();
});
afterAll(() => server.close());

/**
 * A renewal service like the real one: each credential works once. The cookie is shared by all
 * tabs, as in a browser; two renewals at once would send the same credential twice.
 */
function renewalService() {
  const state = { credential: 1, inFlight: 0, mostAtOnce: 0, reused: 0 };
  server.use(
    http.post('*/api/auth/refresh', async () => {
      const sent = state.credential;
      state.inFlight++;
      state.mostAtOnce = Math.max(state.mostAtOnce, state.inFlight);
      await delay(20);
      state.inFlight--;
      if (sent !== state.credential) {
        state.reused++;
        return HttpResponse.json({}, { status: 401 });
      }
      state.credential++;
      return HttpResponse.json({
        accessToken: `token-${state.credential}`,
        expiresAt: '2026-12-21T00:00:00Z',
      });
    }),
  );
  return state;
}

/** Web Locks as browsers give them: one holder of a name at a time, across tabs. */
function webLocks() {
  let tail: Promise<unknown> = Promise.resolve();
  return {
    request: (_: string, work: () => Promise<unknown>) => {
      const run = tail.then(work, work);
      tail = run.catch(() => undefined);
      return run;
    },
  };
}

describe('session', () => {
  it('AC-9: two tabs renewing at the same time renew one after the other and both stay signed in', async () => {
    const state = renewalService();
    vi.stubGlobal('navigator', { ...navigator, locks: webLocks() });

    // A second tab is a second module instance sharing the browser's lock manager.
    vi.resetModules();
    const other = (await import('../session')).session;
    const results = await Promise.all([session.renew(), other.renew()]);

    expect(results).toEqual([true, true]);
    expect(state.mostAtOnce).toBe(1);
    expect(state.reused).toBe(0);
    expect(session.token()).not.toBe(other.token());
  });

  it('review M-1: sign-out waits for a renewal another tab has in flight', async () => {
    const order: string[] = [];
    server.use(
      http.post('*/api/auth/refresh', async () => {
        order.push('renewal starts');
        await delay(30);
        order.push('renewal ends');
        return HttpResponse.json({ accessToken: 'yeni', expiresAt: '2026-12-21T00:00:00Z' });
      }),
      http.post('*/api/auth/sign-out', () => {
        order.push('sign-out');
        return new HttpResponse(null, { status: 204 });
      }),
    );
    vi.stubGlobal('navigator', { ...navigator, locks: webLocks() });
    vi.resetModules();
    const other = (await import('../session')).session;

    const renewing = other.renew();
    await session.signOut();
    await renewing;
    expect(order).toEqual(['renewal starts', 'renewal ends', 'sign-out']);
  });

  it('shares one renewal among the requests of a tab', async () => {
    const state = renewalService();
    const results = await Promise.all([session.renew(), session.renew(), session.renew()]);
    expect(results).toEqual([true, true, true]);
    expect(state.credential).toBe(2);
  });

  it('a refused renewal ends the session and tells the application', async () => {
    server.use(http.post('*/api/auth/refresh', () => HttpResponse.json({}, { status: 401 })));
    const expired = vi.fn();
    session.onExpired(expired);
    expect(await session.renew()).toBe(false);
    expect(session.token()).toBeNull();
    expect(expired).toHaveBeenCalledOnce();
  });

  it('sends the access token and, on a 401, renews once and repeats the request once', async () => {
    renewalService();
    const seen: (string | null)[] = [];
    server.use(
      http.get('*/api/session', ({ request }) => {
        const header = request.headers.get('Authorization');
        seen.push(header);
        return header === 'Bearer token-2'
          ? HttpResponse.json({
              organizationId: 'a',
              organizationName: 'A',
              userId: 'u',
              userName: 'U',
              role: 'Owner',
            })
          : HttpResponse.json({}, { status: 401 });
      }),
    );
    const { data } = await api.GET('/api/session');
    expect(data?.organizationName).toBe('A');
    expect(seen).toEqual([null, 'Bearer token-2']);
  });

  it('sign-out forgets the token and asks the server to revoke', async () => {
    renewalService();
    await session.renew();
    const signOut = vi.fn(() => new HttpResponse(null, { status: 204 }));
    server.use(http.post('*/api/auth/sign-out', signOut));
    await session.signOut();
    expect(session.token()).toBeNull();
    expect(signOut).toHaveBeenCalledOnce();
  });
});
