import '@fontsource-variable/inter';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { AppShell } from './AppShell';
import './app.css';
import { AuthGate } from './auth/AuthGate';
import { SystemStatus } from './SystemStatus';

const root = document.getElementById('root');
if (!root) {
  throw new Error('The page has no #root element.');
}

createRoot(root).render(
  <StrictMode>
    <AuthGate>
      {(signOut) => (
        <AppShell onSignOut={signOut}>
          <SystemStatus />
        </AppShell>
      )}
    </AuthGate>
  </StrictMode>,
);
