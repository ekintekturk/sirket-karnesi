import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { api } from '../../../shared/api/client';
import { AppShell } from '../../AppShell';
import { AuthGate } from '../AuthGate';
import { session } from '../session';

const server = setupServer();
let release: () => void = () => undefined;

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  server.resetHandlers();
  session.reset();
});
afterAll(() => server.close());

const token = { accessToken: 'erisim-jetonu', expiresAt: '2026-12-21T00:00:00Z' };

function renderPage() {
  render(
    <AuthGate>
      {(signOut) => <AppShell onSignOut={() => void signOut()}>uygulama içeriği</AppShell>}
    </AuthGate>,
  );
}

/** Records whether the form ever appeared, however briefly. */
function watchForForm() {
  const seen = { form: false };
  const observer = new MutationObserver(() => {
    seen.form ||= document.querySelector('input[type="password"]') !== null;
  });
  observer.observe(document.body, { childList: true, subtree: true });
  return { seen, stop: () => observer.disconnect() };
}

describe('AuthGate', () => {
  it('AC-3: on reload with a live session it announces loading, then opens the application without the form', async () => {
    const held = new Promise<void>((resolve) => (release = resolve));
    server.use(
      http.post('*/api/auth/refresh', async () => {
        await held;
        return HttpResponse.json(token);
      }),
    );
    const watch = watchForForm();
    renderPage();

    expect(screen.getByRole('status')).toHaveTextContent('Oturum kontrol ediliyor…');
    release();
    expect(await screen.findByText('uygulama içeriği')).toBeInTheDocument();
    watch.stop();
    expect(watch.seen.form).toBe(false);
    expect(screen.queryByLabelText('Parola')).not.toBeInTheDocument();
  });

  it('without a session it shows the sign-in form, and signing in opens the application', async () => {
    const user = userEvent.setup();
    server.use(
      http.post('*/api/auth/refresh', () => HttpResponse.json({}, { status: 401 })),
      http.post('*/api/auth/sign-in', () => HttpResponse.json(token)),
    );
    renderPage();

    await user.type(await screen.findByLabelText('E-posta'), 'ayse@ornek.test');
    await user.type(screen.getByLabelText('Parola'), 'parola');
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));
    expect(await screen.findByText('uygulama içeriği')).toBeInTheDocument();
    expect(
      screen.queryByText('Oturumunuz sona erdi. Devam etmek için yeniden giriş yapın.'),
    ).not.toBeInTheDocument();
  });

  it('AC-10: signing out revokes on the server and leads to the sign-in form', async () => {
    const user = userEvent.setup();
    let revoked = 0;
    server.use(
      http.post('*/api/auth/refresh', () => HttpResponse.json(token)),
      http.post('*/api/auth/sign-out', () => {
        revoked++;
        return new HttpResponse(null, { status: 204 });
      }),
    );
    renderPage();

    await user.click(await screen.findByRole('button', { name: 'Çıkış yap' }));
    expect(await screen.findByLabelText('Parola')).toBeInTheDocument();
    expect(revoked).toBe(1);
    expect(session.token()).toBeNull();
    expect(screen.queryByText('uygulama içeriği')).not.toBeInTheDocument();
  });

  it('AC-9: a refused renewal while the application is open shows "session expired"', async () => {
    let renewals = 0;
    server.use(
      http.post('*/api/auth/refresh', () =>
        ++renewals === 1 ? HttpResponse.json(token) : HttpResponse.json({}, { status: 401 }),
      ),
      http.get('*/api/session', () => HttpResponse.json({}, { status: 401 })),
    );
    renderPage();
    await screen.findByText('uygulama içeriği');

    await api.GET('/api/session');
    expect(
      await screen.findByText('Oturumunuz sona erdi. Devam etmek için yeniden giriş yapın.'),
    ).toBeInTheDocument();
    expect(screen.getByLabelText('Parola')).toBeInTheDocument();
    expect(screen.queryByText('uygulama içeriği')).not.toBeInTheDocument();
  });
});
