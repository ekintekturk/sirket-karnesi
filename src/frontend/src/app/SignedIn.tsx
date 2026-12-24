import { useState } from 'react';
import { AppShell } from './AppShell';
import { type Identity, Scorecard } from './Scorecard';

/** The signed-in application: the scorecard is the opening screen (spec 0003, R1, R2). */
export function SignedIn({ signOut }: { signOut: () => void }) {
  const [identity, setIdentity] = useState<Identity | null>(null);
  return (
    <AppShell onSignOut={signOut} identity={identity}>
      <Scorecard onIdentity={setIdentity} />
    </AppShell>
  );
}
