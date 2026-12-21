import { api, registerAccess } from '../../shared/api/client';

/**
 * The session in this tab. The access token lives in memory only; the renewal credential is an
 * httpOnly cookie the page never sees. Renewals of all tabs run one after another under a Web Lock:
 * each renewal uses up the cookie it sends, so two at once would look like reuse (spec 0002, AC-9).
 */
export type SignInResult =
  | { kind: 'signed-in' }
  | { kind: 'wrong' }
  | { kind: 'throttled'; retryAfterSeconds: number }
  | { kind: 'unavailable' };

type Listener = () => void;

let accessToken: string | null = null;
let renewing: Promise<boolean> | null = null;
let tail: Promise<unknown> = Promise.resolve();
const expiredListeners = new Set<Listener>();

const LOCK = 'sirket-karnesi-renewal';

/** Runs work exclusively across tabs, or within this tab where the browser has no Web Locks. */
function exclusively<T>(work: () => Promise<T>): Promise<T> {
  const locks = (globalThis.navigator as Navigator | undefined)?.locks;
  if (locks) {
    return locks.request(LOCK, () => work()) as unknown as Promise<T>;
  }
  const run = tail.then(work, work);
  tail = run.catch(() => undefined);
  return run;
}

async function renewOnce(): Promise<boolean> {
  try {
    const { data } = await api.POST('/api/auth/refresh');
    accessToken = data?.accessToken ?? null;
  } catch {
    accessToken = null;
  }
  return accessToken !== null;
}

export const session = {
  token: () => accessToken,

  /** Renewal shared by every caller in this tab; serialized with the other tabs. */
  renew(): Promise<boolean> {
    renewing ??= exclusively(renewOnce).finally(() => {
      renewing = null;
    });
    return renewing.then((renewed) => {
      if (!renewed) {
        expiredListeners.forEach((listener) => listener());
      }
      return renewed;
    });
  },

  /** On page load: a live renewal credential gives a session without the form. */
  restore(): Promise<boolean> {
    renewing ??= exclusively(renewOnce).finally(() => {
      renewing = null;
    });
    return renewing;
  },

  async signIn(email: string, password: string): Promise<SignInResult> {
    try {
      const { data, response } = await api.POST('/api/auth/sign-in', { body: { email, password } });
      if (data) {
        accessToken = data.accessToken;
        return { kind: 'signed-in' };
      }
      if (response.status === 401) {
        return { kind: 'wrong' };
      }
      if (response.status === 429) {
        const seconds = Number(response.headers.get('Retry-After'));
        return { kind: 'throttled', retryAfterSeconds: Number.isFinite(seconds) ? seconds : 0 };
      }
    } catch {
      // No answer is the service error too.
    }
    return { kind: 'unavailable' };
  },

  /** Under the same lock as renewal: no renewal of another tab can hand out a credential meanwhile. */
  signOut(): Promise<void> {
    accessToken = null;
    return exclusively(async () => {
      try {
        await api.POST('/api/auth/sign-out');
      } catch {
        // The local session is gone either way; the server revokes when it is reachable.
      }
    });
  },

  /** Called when a renewal is refused while the application is open. */
  onExpired(listener: Listener): () => void {
    expiredListeners.add(listener);
    return () => expiredListeners.delete(listener);
  },

  /** Tests only: forget everything this tab knows. */
  reset() {
    accessToken = null;
    renewing = null;
    tail = Promise.resolve();
    expiredListeners.clear();
  },
};

registerAccess(session);
