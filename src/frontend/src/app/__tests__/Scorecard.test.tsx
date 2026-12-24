import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { AppShell } from '../AppShell';
import { type Identity, Scorecard } from '../Scorecard';

const url = '*/api/scorecard';
const card = {
  organizationName: 'Örnek Mühendislik A.Ş.',
  userName: 'Ayşe Yılmaz',
  role: 'Owner',
  year: 2026,
  month: 12,
  isEmpty: true,
};
const answered = (body: object = card) => http.get(url, () => HttpResponse.json(body));
const server = setupServer();

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  server.resetHandlers();
  vi.useRealTimers();
});
afterAll(() => server.close());

function renderPage() {
  function Page() {
    return <Scorecard />;
  }
  render(
    <AppShell onSignOut={() => undefined}>
      <Page />
    </AppShell>,
  );
}

describe('Scorecard', () => {
  it('announces loading while the shell and menu are already there', () => {
    server.use(http.get(url, () => delay('infinite')));
    renderPage();
    expect(screen.getByRole('status')).toHaveTextContent('Karne yükleniyor…');
    expect(screen.getByRole('navigation', { name: 'Ana menü' })).toBeInTheDocument();
    // aria-busy would let a screen reader hold the announcement back (review 0003, M-1).
    expect(screen.getByRole('status').closest('[aria-busy]')).toBeNull();
    expect(screen.getByRole('status').querySelector('[aria-busy]')).toBeNull();
  });

  it.each([
    ['Owner', 'Sahip'],
    ['Sales', 'Satış'],
    ['Finance', 'Finans'],
    ['Viewer', 'Görüntüleyici'],
  ])('shows the empty scorecard with name and role for %s', async (role, label) => {
    server.use(answered({ ...card, role }));
    const seen: Identity[] = [];
    render(<Scorecard onIdentity={(identity) => seen.push(identity)} />);
    expect(
      await screen.findByRole('heading', { level: 1, name: 'Örnek Mühendislik A.Ş.' }),
    ).toBeInTheDocument();
    expect(seen).toEqual([
      { organizationName: 'Örnek Mühendislik A.Ş.', userName: 'Ayşe Yılmaz', role },
    ]);
    const { roleLabel } = await import('../Scorecard');
    expect(roleLabel(role)).toBe(label);
  });

  it('shows exactly the approved empty message and no figures', async () => {
    server.use(answered());
    renderPage();
    const status = screen.getByRole('status');
    expect(
      await screen.findByRole('heading', { level: 2, name: 'Henüz karne verisi yok' }),
    ).toBeInTheDocument();
    expect(status).toHaveTextContent(
      /^Henüz karne verisi yokTeklif, iş ve tahsilat kayıtları eklendikçe kurumunuzun karnesi burada oluşacak\.$/,
    );
    expect(status.textContent).not.toMatch(/\d/);
    expect(status.querySelector('img, canvas, table')).toBeNull();
  });

  it.each([
    [2026, 11, 'Kasım 2026'],
    [2026, 12, 'Aralık 2026'],
    [2027, 1, 'Ocak 2027'],
  ])('shows the period %i/%i in Turkish as the service computed it', async (year, month, label) => {
    server.use(answered({ ...card, year, month }));
    renderPage();
    expect(await screen.findByText(label)).toBeInTheDocument();
  });

  it('never shows the system ready screen', async () => {
    server.use(answered());
    renderPage();
    await screen.findByText('Henüz karne verisi yok');
    expect(document.body).not.toHaveTextContent('Sistem hazır');
  });

  it.each([
    ['the service is stopped', () => HttpResponse.error()],
    [
      'the service fails',
      () =>
        HttpResponse.json({ title: 'Npgsql: connection refused', status: 500 }, { status: 500 }),
    ],
    ['the user is gone', () => HttpResponse.json({ status: 404 }, { status: 404 })],
    ['a proxy answers with a page', () => HttpResponse.html('<h1>502 Bad Gateway</h1>')],
    ['the answer is something else', () => HttpResponse.json({ status: 'starting' })],
    ['the answer is empty', () => HttpResponse.json({})],
    ['the month is out of range', () => HttpResponse.json({ ...card, month: 13 })],
  ])('shows the error without details when %s', async (_, answer) => {
    server.use(http.get(url, answer));
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(
      /^Servise ulaşılamıyorŞu an sunucuya bağlanamıyoruz\. Birkaç saniye sonra yeniden deneyin\.Yeniden dene$/,
    );
    expect(document.body).not.toHaveTextContent(/npgsql|404|500|502|starting/i);
  });

  it('gives up after ten seconds', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    server.use(http.get(url, () => delay('infinite')));
    renderPage();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(9_000);
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_500);
    });
    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });

  it('retries with "Yeniden dene" without a reload and keeps keyboard focus', async () => {
    const user = userEvent.setup();
    server.use(http.get(url, () => HttpResponse.error()));
    renderPage();
    const retry = await screen.findByRole('button', { name: 'Yeniden dene' });

    server.use(answered());
    retry.focus();
    await user.keyboard('{Enter}');
    expect(await screen.findByText('Henüz karne verisi yok')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(document.body).not.toHaveFocus();
  });

  it('lets a long organization name wrap', async () => {
    const long =
      'Çok Uzun Adlı Örnek Mühendislik Müşavirlik İnşaat Taahhüt Sanayi ve Ticaret Anonim Şirketi';
    server.use(answered({ ...card, organizationName: long }));
    renderPage();
    const heading = await screen.findByRole('heading', { level: 1, name: long });
    expect(heading.closest('.page-title')).not.toBeNull();
  });
});
