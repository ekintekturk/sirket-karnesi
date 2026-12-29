import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { QuoteDetail } from '../QuoteDetail';
import { detail, people, row } from './world';
import { noHistory } from '../../jobs/__tests__/world';

const server = setupServer(...noHistory);
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const withState = (state: string, over: Record<string, unknown> = {}) => ({
  ...detail,
  quote: row({ state }),
  version: 4,
  result: null,
  ...over,
});

const closed = withState('Lost', {
  result: {
    outcome: 'Lost',
    reason: 'Competitor',
    note: 'rakip 3 ay daha kısa teslim verdi',
    closedOn: '2026-12-18',
    closedByName: 'Aslı Demir',
  },
});

function show(answer: object, role = 'Owner') {
  server.use(http.get('*/api/quotes/:id', () => HttpResponse.json(answer)));
  const changed = vi.fn();
  render(<QuoteDetail id="q-1" role={role} people={people} onChanged={changed} />);
  return changed;
}

describe('Quote actions (spec 0006)', () => {
  it('shows the badge and the responsible person', async () => {
    show(withState('Sent'));

    expect(await screen.findByText('GÖNDERİLDİ')).toBeInTheDocument();
    expect(screen.getByText('Sorumlu: Aslı Demir')).toBeInTheDocument();
  });

  it('shows the actions the state and role allow', async () => {
    show(withState('Draft'));
    expect(await screen.findByRole('button', { name: 'Revizyon ekle' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Gönder' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Sonuçlandır' })).toBeInTheDocument();
    expect(screen.getByText(/yalnız “Vazgeçildi” olarak/)).toBeInTheDocument();
  });

  it('offers no sending on a sent quote and sending on a revising one', async () => {
    show(withState('Sent'), 'Sales');
    expect(await screen.findByRole('button', { name: 'Revizyon ekle' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Gönder' })).not.toBeInTheDocument();
  });

  it('shows sending on a revising quote', async () => {
    show(withState('Revising'), 'Sales');
    expect(await screen.findByRole('button', { name: 'Gönder' })).toBeInTheDocument();
  });

  it('shows no action on a closed quote', async () => {
    show(closed);

    expect(await screen.findByText('Sonuç: Kaybedildi · neden: Rakip')).toBeInTheDocument();
    expect(screen.getByText('18.12.2026 · Aslı Demir')).toBeInTheDocument();
    expect(screen.getByText('Not: rakip 3 ay daha kısa teslim verdi')).toBeInTheDocument();
    for (const name of ['Revizyon ekle', 'Gönder', 'Sonuçlandır', 'Devret']) {
      expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
    }
    expect(screen.getByRole('button', { name: 'Müşteriyi düzenle' })).toBeInTheDocument();
  });

  it('shows results but no action to finance', async () => {
    show(closed, 'Finance');
    expect(await screen.findByText('Sonuç: Kaybedildi · neden: Rakip')).toBeInTheDocument();

    show(withState('Sent'), 'Finance');
    expect(await screen.findAllByText('GÖNDERİLDİ')).not.toHaveLength(0);
    expect(screen.queryByRole('button', { name: 'Revizyon ekle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Sonuçlandır' })).not.toBeInTheDocument();
  });

  it('sends with the version it saw and reloads', async () => {
    const user = userEvent.setup();
    let sent: unknown = null;
    server.use(
      http.post('*/api/quotes/:id/send', async ({ request }) => {
        sent = await request.json();
        return HttpResponse.json({ version: 5 });
      }),
    );
    const changed = show(withState('Draft'));

    await user.click(await screen.findByRole('button', { name: 'Gönder' }));

    expect(sent).toEqual({ version: 4 });
    expect(changed).toHaveBeenCalled();
  });

  it('sends once on a double click and shows no conflict', async () => {
    const user = userEvent.setup();
    let calls = 0;
    let release: () => void = () => {};
    server.use(
      http.post('*/api/quotes/:id/send', async () => {
        calls += 1;
        await new Promise<void>((resolve) => (release = resolve));
        return HttpResponse.json({ version: 5 });
      }),
    );
    const changed = show(withState('Draft'));
    const send = await screen.findByRole('button', { name: 'Gönder' });

    await user.click(send);
    expect(send).toBeDisabled();
    await user.click(send);
    release();

    await vi.waitFor(() => expect(changed).toHaveBeenCalled());
    expect(calls).toBe(1);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('shows the conflict message', async () => {
    const user = userEvent.setup();
    server.use(
      http.post('*/api/quotes/:id/send', () => HttpResponse.json({ status: 409 }, { status: 409 })),
    );
    const changed = show(withState('Draft'));

    await user.click(await screen.findByRole('button', { name: 'Gönder' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Teklif bu arada değişti; sayfayı yenileyin.',
    );
    expect(changed).not.toHaveBeenCalled();
    expect(within(screen.getByRole('complementary')).getByText('TASLAK')).toBeInTheDocument();
  });
});

describe('History on the quote (spec 0012, AC-2, AC-7)', () => {
  it('shows the history to the Owner and Sales, not to Finance or the Viewer', async () => {
    for (const [role, shown] of [
      ['Owner', true],
      ['Sales', true],
      ['Finance', false],
      ['Viewer', false],
    ] as const) {
      show(withState('Sent'), role);
      await screen.findByText('GÖNDERİLDİ');
      expect(screen.queryByRole('region', { name: 'Geçmiş' }) !== null).toBe(shown);
      cleanup();
    }
  });

  it('reloads the history after sending and after a hand-over', async () => {
    let asked = 0;
    server.use(
      http.get('*/api/quotes/:id/history', () => {
        asked += 1;
        return HttpResponse.json({ since: '2026-12-29', entries: [], hasMore: false });
      }),
      http.post('*/api/quotes/:id/send', () => HttpResponse.json({ version: 5 })),
      http.put('*/api/quotes/:id/responsible', () => new HttpResponse(null, { status: 204 })),
    );
    const user = userEvent.setup();
    show(withState('Draft'));
    await user.click(await screen.findByRole('button', { name: 'Gönder' }));
    await vi.waitFor(() => expect(asked).toBe(2));

    await user.selectOptions(await screen.findByLabelText('Sorumluyu değiştir'), 'Ayşe Yılmaz');
    await user.click(screen.getByRole('button', { name: 'Devret' }));
    await vi.waitFor(() => expect(asked).toBe(3));
  });
});
