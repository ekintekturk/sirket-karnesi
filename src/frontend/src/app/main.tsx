import '@fontsource-variable/inter';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import './app.css';
import { AuthGate } from './auth/AuthGate';
import { SignedIn } from './SignedIn';

const root = document.getElementById('root');
if (!root) {
  throw new Error('The page has no #root element.');
}

createRoot(root).render(
  <StrictMode>
    <AuthGate>{(signOut) => <SignedIn signOut={signOut} />}</AuthGate>
  </StrictMode>,
);
