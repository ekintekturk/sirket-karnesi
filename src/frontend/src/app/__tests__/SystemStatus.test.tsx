import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { AppShell } from '../AppShell';
import { SystemStatus } from '../SystemStatus';

const url = '*/api/system/status';
const ready = http.get(url, () => HttpResponse.json({ status: 'ready' }));
const server = setupServer();

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

function renderPage() {
  render(
    <AppShell onSignOut={() => undefined}>
      <SystemStatus />
    </AppShell>,
  );
}

describe('SystemStatus', () => {
  it('shows and announces loading while the shell and menu are already there', async () => {
    server.use(http.get(url, () => delay('infinite')));
    renderPage();
    expect(screen.getByRole('status')).toHaveTextContent('Sistem durumu yükleniyor…');
    expect(screen.getByRole('navigation', { name: 'Ana menü' })).toBeInTheDocument();
    expect(screen.queryByText('Sistem hazır')).not.toBeInTheDocument();
  });

  it('shows ready only after the service said so', async () => {
    server.use(ready);
    renderPage();
    expect(await screen.findByRole('heading', { name: 'Sistem hazır' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Sistem hazır');
    expect(screen.queryByText('Sistem durumu yükleniyor…')).not.toBeInTheDocument();
  });

  it.each([
    ['the service is stopped', () => HttpResponse.error()],
    [
      'the database is stopped',
      () =>
        HttpResponse.json({ title: 'Npgsql: connection refused', status: 503 }, { status: 503 }),
    ],
    ['a proxy answers with a page', () => HttpResponse.html('<h1>502 Bad Gateway</h1>')],
    ['the answer is something else', () => HttpResponse.json({ status: 'starting' })],
  ])('shows one plain error when %s', async (_, answer) => {
    server.use(http.get(url, answer));
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(
      /^Servise ulaşılamıyorŞu an sunucuya bağlanamıyoruz\. Birkaç saniye sonra yeniden deneyin\.Yeniden dene$/,
    );
    expect(document.body).not.toHaveTextContent(/npgsql|502|503/i);
  });

  it('recovers with "Yeniden dene", without a reload and without losing keyboard focus', async () => {
    const user = userEvent.setup();
    server.use(http.get(url, () => HttpResponse.error()));
    renderPage();
    const retry = await screen.findByRole('button', { name: 'Yeniden dene' });

    server.use(ready);
    retry.focus();
    await user.keyboard('{Enter}');
    expect(await screen.findByText('Sistem hazır')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(document.body).not.toHaveFocus();
  });
});
