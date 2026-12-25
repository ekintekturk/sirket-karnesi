import { useEffect, useState } from 'react';
import { strings } from '../shared/strings.tr';
import { AppShell, type Page } from './AppShell';
import { Pipeline } from './quotes/Pipeline';
import { askIdentity, type Identity, Scorecard } from './Scorecard';

const pageOf = (hash: string): Page => (hash.startsWith('#/teklifler') ? 'quotes' : 'scorecard');

/** The page of the address; follows the back and forward buttons. */
function useAddress(): Page {
  const [page, setPage] = useState(() => pageOf(window.location.hash));
  useEffect(() => {
    const follow = () => setPage(pageOf(window.location.hash));
    window.addEventListener('hashchange', follow);
    return () => window.removeEventListener('hashchange', follow);
  }, []);
  return page;
}

/**
 * The signed-in application: the scorecard opens it (spec 0003); the pipeline is "#/teklifler"
 * (spec 0005). The pipeline needs the caller's role, read once from the scorecard service.
 */
export function SignedIn({ signOut }: { signOut: () => void }) {
  const page = useAddress();
  const [identity, setIdentity] = useState<Identity | null>(null);
  const [failedAttempt, setFailedAttempt] = useState<number | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (page !== 'quotes' || identity) {
      return;
    }
    const leaving = new AbortController();
    const asked = attempt;
    void askIdentity(leaving.signal).then((found) => {
      if (!leaving.signal.aborted) {
        if (found) {
          setIdentity(found);
        } else {
          setFailedAttempt(asked);
        }
      }
    });
    return () => leaving.abort();
  }, [page, identity, attempt]);

  const identityFailed = failedAttempt === attempt;
  return (
    <AppShell onSignOut={signOut} identity={identity} page={page}>
      {page === 'scorecard' && <Scorecard onIdentity={setIdentity} />}
      {page === 'quotes' && identity && <Pipeline role={identity.role} />}
      {page === 'quotes' && !identity && !identityFailed && (
        <div role="status" className="panel panel-loading">
          {strings.quotes.loading}
        </div>
      )}
      {page === 'quotes' && !identity && identityFailed && (
        <section role="alert" className="panel panel-error">
          <h2>{strings.scorecard.error.title}</h2>
          <p>{strings.scorecard.error.text}</p>
          <button type="button" className="primary" onClick={() => setAttempt((n) => n + 1)}>
            {strings.scorecard.error.retry}
          </button>
        </section>
      )}
    </AppShell>
  );
}
