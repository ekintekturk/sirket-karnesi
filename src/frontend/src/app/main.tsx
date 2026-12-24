import '@fontsource-variable/inter';
import { StrictMode, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { AppShell } from './AppShell';
import './app.css';
import { AuthGate } from './auth/AuthGate';
import { type Identity, Scorecard } from './Scorecard';

const root = document.getElementById('root');
if (!root) {
  throw new Error('The page has no #root element.');
}

/** The signed-in application: the scorecard is the opening screen (spec 0003, R1). */
function SignedIn({ signOut }: { signOut: () => void }) {
  const [identity, setIdentity] = useState<Identity | null>(null);
  return (
    <AppShell onSignOut={signOut} identity={identity}>
      <Scorecard onIdentity={setIdentity} />
    </AppShell>
  );
}

createRoot(root).render(
  <StrictMode>
    <AuthGate>{(signOut) => <SignedIn signOut={signOut} />}</AuthGate>
  </StrictMode>,
);
