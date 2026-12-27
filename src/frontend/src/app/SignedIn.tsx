import { useEffect, useState } from 'react';
import { strings } from '../shared/strings.tr';
import { AppShell, type Page } from './AppShell';
import type { Month } from './jobs/allocation';
import { JobDetail } from './jobs/JobDetail';
import { Jobs } from './jobs/Jobs';
import { Pipeline } from './quotes/Pipeline';
import { askIdentity, type Identity, Scorecard } from './Scorecard';

interface Address {
  page: Page;
  jobId: string | null;
}

/** "#/teklifler" (spec 0005); "#/isler" and "#/isler/<id>" (spec 0007); anything else the scorecard. */
const addressOf = (hash: string): Address => {
  if (hash.startsWith('#/teklifler')) {
    return { page: 'quotes', jobId: null };
  }
  const job = /^#\/isler(?:\/([^/?#]+))?/.exec(hash);
  if (job) {
    return { page: 'jobs', jobId: job[1] ? decodeURIComponent(job[1]) : null };
  }
  return { page: 'scorecard', jobId: null };
};

/** The page of the address; follows the back and forward buttons. */
function useAddress(): Address {
  const [address, setAddress] = useState(() => addressOf(window.location.hash));
  useEffect(() => {
    const follow = () => setAddress(addressOf(window.location.hash));
    window.addEventListener('hashchange', follow);
    return () => window.removeEventListener('hashchange', follow);
  }, []);
  return address;
}

/** The organization's month from the service; the browser's only if the service gave none. */
const monthOf = (identity: Identity): Month => {
  if (identity.year && identity.month) {
    return { year: identity.year, month: identity.month };
  }
  const now = new Date();
  return { year: now.getFullYear(), month: now.getMonth() + 1 };
};

/**
 * The signed-in application: the scorecard opens it (spec 0003); the pipeline is "#/teklifler"
 * (spec 0005), the jobs "#/isler" (spec 0007). Those pages need the caller's role, read once from
 * the scorecard service.
 */
export function SignedIn({ signOut }: { signOut: () => void }) {
  const { page, jobId } = useAddress();
  const [identity, setIdentity] = useState<Identity | null>(null);
  const [failedAttempt, setFailedAttempt] = useState<number | null>(null);
  const [attempt, setAttempt] = useState(0);
  const needsRole = page !== 'scorecard';

  // The scorecard reports who the caller is but not the month; the jobs and the pipeline ask once
  // more for the organization's month (spec 0007, R4).
  const [monthAsked, setMonthAsked] = useState(false);
  const known = identity !== null && (identity.year !== undefined || monthAsked);
  useEffect(() => {
    if (!needsRole || known) {
      return;
    }
    const leaving = new AbortController();
    const asked = attempt;
    void askIdentity(leaving.signal).then((found) => {
      if (!leaving.signal.aborted) {
        if (found) {
          setMonthAsked(true);
          setIdentity(found);
        } else if (!identity) {
          setFailedAttempt(asked);
        }
      }
    });
    return () => leaving.abort();
  }, [needsRole, known, identity, attempt]);

  const identityFailed = failedAttempt === attempt;
  return (
    <AppShell onSignOut={signOut} identity={identity} page={page}>
      {page === 'scorecard' && <Scorecard onIdentity={setIdentity} />}
      {page === 'quotes' && identity && (
        <Pipeline role={identity.role} current={monthOf(identity)} />
      )}
      {page === 'jobs' && identity && !jobId && (
        <Jobs role={identity.role} current={monthOf(identity)} />
      )}
      {page === 'jobs' && identity && jobId && (
        <JobDetail key={jobId} id={jobId} role={identity.role} />
      )}
      {needsRole && !identity && !identityFailed && (
        <div role="status" className="panel panel-loading">
          {page === 'jobs' ? strings.jobs.loading : strings.quotes.loading}
        </div>
      )}
      {needsRole && !identity && identityFailed && (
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
