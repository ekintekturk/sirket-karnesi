import { type ReactNode, useEffect, useState } from 'react';
import { strings } from '../../shared/strings.tr';
import { SignIn } from './SignIn';
import { session } from './session';

type State = 'restoring' | 'signed-out' | 'expired' | 'signed-in';

/**
 * Restoring → sign-in → application (spec 0002, User experience). While a session is being
 * restored, only the announced loading shows, never the form.
 */
export function AuthGate({ children }: { children: (signOut: () => Promise<void>) => ReactNode }) {
  const [state, setState] = useState<State>('restoring');

  useEffect(() => {
    let current = true;
    void session.restore().then((restored) => {
      if (current) {
        setState(restored ? 'signed-in' : 'signed-out');
      }
    });
    const stop = session.onExpired(() => setState('expired'));
    return () => {
      current = false;
      stop();
    };
  }, []);

  async function signOut() {
    await session.signOut();
    setState('signed-out');
  }

  if (state === 'restoring') {
    return (
      <div className="auth-page">
        <div className="auth-bar">
          <div className="brand">
            {strings.brand.first} <span>{strings.brand.second}</span>
          </div>
        </div>
        <main className="auth-main">
          <div role="status" className="panel panel-loading auth-card">
            <p>{strings.signIn.restoring}</p>
            <div className="bar bar-short" />
            <div className="bar bar-medium" />
          </div>
        </main>
      </div>
    );
  }

  if (state === 'signed-in') {
    return children(signOut);
  }

  return (
    <SignIn key={state} expired={state === 'expired'} onSignedIn={() => setState('signed-in')} />
  );
}
