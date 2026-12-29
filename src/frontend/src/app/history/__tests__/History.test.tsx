import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { History } from '../History';

const server = setupServer();
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const values = (over: Record<string, unknown> = {}) => ({
  lineYear: null,
  lineMonth: null,
  amount: null,
  collected: null,
  rest: null,
  date: null,
  note: null,
  count: null,
  stillCollected: null,
  previousState: null,
  revision: null,
  reason: null,
  template: null,
  installments: null,
  monthlyAmount: null,
  startYear: null,
  startMonth: null,
  endYear: null,
  endMonth: null,
  quoteNumber: null,
  fromName: null,
  toName: null,
  ...over,
});

const entry = (
  id: string,
  kind: string,
  over: Record<string, unknown> = {},
  at = '2026-12-27T12:00',
) => ({
  id,
  at,
  kind,
  actorName: 'Ekin Tektürk',
  values: values(over),
});

const page = (entries: object[], hasMore = false) => ({ since: '2026-12-29', entries, hasMore });

function answer(path: 'jobs' | 'quotes', ...pages: object[]) {
  const asked: string[] = [];
  server.use(
    http.get(`*/api/${path}/:id/history`, ({ request }) => {
      asked.push(new URL(request.url).search);
      return HttpResponse.json(pages[Math.min(asked.length - 1, pages.length - 1)]);
    }),
  );
  return asked;
}

const lines = () =>
  within(screen.getByRole('list'))
    .getAllByRole('listitem')
    .map((li) => li.textContent);

describe('History (spec 0012)', () => {
  it('words every job entry as the spec writes it, newest first', async () => {
    answer(
      'jobs',
      page([
        entry('e7', 'JobCancelled', { count: 3, amount: 90000, stillCollected: 10000.5 }),
        entry('e6', 'JobCompleted', { count: 3, amount: 90000 }),
        entry('e5', 'CollectionUndone', {
          lineYear: 2026,
          lineMonth: 12,
          collected: 33333.34,
          date: '2026-12-21',
          note: 'havale',
        }),
        entry('e4', 'LineCollected', {
          lineYear: 2026,
          lineMonth: 12,
          amount: 33333.34,
          collected: 33333.34,
          rest: 0,
          date: '2026-12-21',
        }),
        entry('e3', 'LineCollected', {
          lineYear: 2026,
          lineMonth: 10,
          amount: 33333.33,
          collected: 10000,
          rest: 23333.33,
          date: '2026-12-20',
          note: 'Havale',
        }),
        entry('e2', 'JobOpened', {
          amount: 60000,
          template: 'MonthlyRecurring',
          monthlyAmount: 10000,
          startYear: 2026,
          startMonth: 9,
          endYear: 2027,
          endMonth: 2,
        }),
        entry('e1', 'JobOpened', {
          amount: 1100000,
          template: 'EqualInstallments',
          installments: 5,
          startYear: 2026,
          startMonth: 12,
          quoteNumber: 'TKF-2026-0041',
        }),
      ]),
    );
    render(<History subject="job" id="j-1" refresh={0} />);

    expect(await screen.findByRole('list')).toBeInTheDocument();
    expect(lines()).toEqual([
      '27.12.2026 12:00 · Ekin Tektürkİş iptal edildi — 3 satır (₺90.000) iptal edildi; tahsil edilen ₺10.000,50 değişmedi',
      '27.12.2026 12:00 · Ekin Tektürkİş tamamlandı — bekleyen 3 satır (₺90.000) tahsil edilmeye devam eder',
      '27.12.2026 12:00 · Ekin TektürkTahsilat geri alındı — Aralık 2026 satırı: ₺33.333,34 (21.12.2026) silindihavale',
      '27.12.2026 12:00 · Ekin TektürkTahsilat — Aralık 2026 satırı: ₺33.333,34 tahsil edildi (21.12.2026)',
      '27.12.2026 12:00 · Ekin TektürkTahsilat — Ekim 2026 satırı: ₺10.000 tahsil edildi (20.12.2026); kalan ₺23.333,33 aynı dönemde bekliyorHavale',
      '27.12.2026 12:00 · Ekin Tektürkİş açıldı — ₺60.000, Aylık tekrarlı · bitiş Şubat 2027, başlangıç Eylül 2026',
      '27.12.2026 12:00 · Ekin Tektürkİş açıldı — ₺1.100.000, 5 eşit taksit, başlangıç Aralık 2026 — TKF-2026-0041 teklifinden',
    ]);
    expect(
      screen.getByText(
        'Geçmiş 29.12.2026 tarihinden itibaren tutulur; öncesindeki işlemler burada görünmez.',
      ),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Daha fazla göster' })).not.toBeInTheDocument();
  });

  it('words every quote entry', async () => {
    answer(
      'quotes',
      page([
        entry('q5', 'QuoteAbandoned', { revision: 0, amount: 120000 }),
        entry('q4', 'QuoteLost', { revision: 1, amount: 380000, reason: 'Competitor' }),
        entry('q3', 'QuoteWon', { revision: 2, amount: 395000 }),
        entry('q2', 'QuoteHandedOver', { fromName: 'Aslı Demir', toName: 'Kerem Aydın' }),
        entry('q1', 'QuoteSent', { revision: 0, amount: 395000 }),
      ]),
    );
    render(<History subject="quote" id="q-1" refresh={0} />);

    expect(await screen.findByRole('list')).toBeInTheDocument();
    expect(lines().map((l) => l?.replace('27.12.2026 12:00 · Ekin Tektürk', ''))).toEqual([
      'Teklif bırakıldı — R0, ₺120.000',
      'Teklif kaybedildi — R1, ₺380.000, neden: Rakip',
      'Teklif kazanıldı — R2, ₺395.000',
      'Teklif devredildi — Aslı Demir → Kerem Aydın',
      'Teklif gönderildi — R0, ₺395.000',
    ]);
  });

  it('shows the empty state with the day the record starts', async () => {
    answer('quotes', page([]));
    render(<History subject="quote" id="q-1" refresh={0} />);

    expect(
      await screen.findByText(
        'Henüz kayıt yok. Geçmiş 29.12.2026 tarihinden itibaren tutulur; öncesindeki işlemler burada görünmez.',
      ),
    ).toBeInTheDocument();
    expect(screen.queryByRole('list')).not.toBeInTheDocument();
  });

  it('loads the next 50 before the last one shown and drops the button at the end', async () => {
    const first = Array.from({ length: 50 }, (_, i) =>
      entry(`e${51 - i}`, 'QuoteSent', { revision: 0, amount: 1 }),
    );
    const asked = answer(
      'quotes',
      page(first, true),
      page([entry('e1', 'QuoteSent', { revision: 0, amount: 1 })]),
    );
    const user = userEvent.setup();
    render(<History subject="quote" id="q-1" refresh={0} />);

    await user.click(await screen.findByRole('button', { name: 'Daha fazla göster' }));

    expect(await screen.findAllByRole('listitem')).toHaveLength(51);
    expect(asked).toEqual(['', '?before=e2']);
    expect(screen.queryByRole('button', { name: 'Daha fazla göster' })).not.toBeInTheDocument();
  });

  it('shows the time as the organization wrote it, whatever the browser zone', async () => {
    const zone = process.env.TZ;
    process.env.TZ = 'America/New_York';
    try {
      answer(
        'quotes',
        page([entry('e1', 'QuoteSent', { revision: 0, amount: 1 }, '2027-02-01T02:30')]),
      );
      render(<History subject="quote" id="q-1" refresh={0} />);

      expect(await screen.findByText('01.02.2027 02:30 · Ekin Tektürk')).toBeInTheDocument();
    } finally {
      process.env.TZ = zone;
    }
  });

  it('is a labelled section, busy while loading, and offers a retry on an error', async () => {
    let fail = true;
    server.use(
      http.get('*/api/jobs/:id/history', () =>
        fail ? new HttpResponse(null, { status: 500 }) : HttpResponse.json(page([])),
      ),
    );
    const user = userEvent.setup();
    render(<History subject="job" id="j-1" refresh={0} />);
    const section = screen.getByRole('region', { name: 'Geçmiş' });
    expect(section).toHaveAttribute('aria-busy', 'true');
    expect(section).toHaveTextContent('Geçmiş yükleniyor…');

    expect(await within(section).findByRole('alert')).toHaveTextContent('Geçmiş yüklenemedi.');
    fail = false;
    await user.click(within(section).getByRole('button', { name: 'Yeniden dene' }));

    expect(await within(section).findByText(/Henüz kayıt yok\./)).toBeInTheDocument();
    expect(section).toHaveAttribute('aria-busy', 'false');
    expect(within(section).queryByRole('alert')).not.toBeInTheDocument();
  });

  it('drops a next page that arrives after an action reloaded the first page', async () => {
    const older = Array.from({ length: 50 }, (_, i) =>
      entry(`e${51 - i}`, 'QuoteSent', { revision: 0, amount: 1 }),
    );
    const reloaded = [entry('e52', 'QuoteWon', { revision: 0, amount: 1 }), ...older.slice(0, 49)];
    let release: () => void = () => {};
    let firstPages = 0;
    server.use(
      http.get('*/api/quotes/:id/history', async ({ request }) => {
        if (new URL(request.url).searchParams.get('before')) {
          await new Promise<void>((resolve) => (release = resolve));
          return HttpResponse.json(page([entry('e1', 'QuoteSent', { revision: 0, amount: 1 })]));
        }
        firstPages += 1;
        return HttpResponse.json(firstPages === 1 ? page(older, true) : page(reloaded, true));
      }),
    );
    const user = userEvent.setup();
    const { rerender } = render(<History subject="quote" id="q-1" refresh={0} />);
    await user.click(await screen.findByRole('button', { name: 'Daha fazla göster' }));

    rerender(<History subject="quote" id="q-1" refresh={1} />);
    expect(await screen.findByText(/Teklif kazanıldı/)).toBeInTheDocument();
    release();

    await waitFor(() => expect(firstPages).toBe(2));
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(screen.getAllByRole('listitem')).toHaveLength(50);
    expect(screen.getByRole('button', { name: 'Daha fazla göster' })).toBeEnabled();
  });

  it('reloads the first page when the page reports an action', async () => {
    const asked = answer(
      'jobs',
      page([
        entry('e1', 'JobOpened', {
          amount: 1,
          template: 'OneOff',
          startYear: 2026,
          startMonth: 12,
        }),
      ]),
      page([
        entry('e2', 'JobCompleted', { count: 0, amount: 0 }),
        entry('e1', 'JobOpened', {
          amount: 1,
          template: 'OneOff',
          startYear: 2026,
          startMonth: 12,
        }),
      ]),
    );
    const { rerender } = render(<History subject="job" id="j-1" refresh={0} />);
    expect(await screen.findAllByRole('listitem')).toHaveLength(1);

    rerender(<History subject="job" id="j-1" refresh={1} />);

    expect(await screen.findByText(/İş tamamlandı/)).toBeInTheDocument();
    expect(screen.getAllByRole('listitem')).toHaveLength(2);
    expect(asked).toEqual(['', '']);
  });
});
