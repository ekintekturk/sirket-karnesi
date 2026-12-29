import { act, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { Pipeline } from '../Pipeline';
import { detail, pageOf, row, standard } from './world';
import { noHistory } from '../../jobs/__tests__/world';

const server = setupServer(...noHistory);
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  server.resetHandlers();
  vi.useRealTimers();
});
afterAll(() => server.close());

describe('Pipeline', () => {
  it('shows the columns, short amounts and the header', async () => {
    const user = userEvent.setup();
    server.use(
      ...standard(
        [
          row(),
          row({
            id: 'q-2',
            number: 'TKF-2026-0041',
            title: 'Hat Modernizasyonu',
            amount: 2140000,
            state: 'Sent',
            currentRevision: 2,
            ageDays: 0,
          }),
        ],
        2535000,
        2,
      ),
    );
    render(<Pipeline role="Owner" />);

    const table = await screen.findByRole('table');
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((h) => h.textContent),
    ).toEqual(['Teklif', 'Müşteri', 'Tutar', 'Durum', 'Yaş', 'Sorumlu']);
    expect(within(table).getByText('₺395 bin')).toBeInTheDocument();
    expect(within(table).getByText('₺2,14 Mn')).toBeInTheDocument();
    expect(within(table).getByText('TKF-2026-0041 · R2')).toBeInTheDocument();
    expect(within(table).getByText('GÖNDERİLDİ')).toBeInTheDocument();
    expect(within(table).getByText('0 g')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(
      'Açık teklifler — ₺2,53 Mn',
    );
    expect(screen.getByText('2 açık')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Depo Otomasyon Sistemi' }));
    const panel = await screen.findByRole('complementary', { name: 'Seçili teklif' });
    expect(screen.getByRole('button', { name: /Depo Otomasyon Sistemi.*seçili/ })).toHaveAttribute(
      'aria-current',
      'true',
    );
    expect(within(panel).getAllByText('₺395.000').length).toBeGreaterThan(0);
    expect(within(panel).getByText(/12\.11\.2026/)).toBeInTheDocument();
    expect(within(panel).getByText('Kerem Aydın', { exact: false })).toBeInTheDocument();
  });

  it('shows the quarter figures and a dash with none', async () => {
    const figures = (
      won: number,
      lost: number,
      byCount: number | null,
      byAmount: number | null,
    ) => ({
      year: 2026,
      quarter: 4,
      won,
      lost,
      winRateByCount: byCount,
      winRateByAmount: byAmount,
    });
    server.use(
      http.get('*/api/quotes', () =>
        HttpResponse.json({ ...pageOf([row()], 395000, 1), figures: figures(6, 2, 0.75, 0.68) }),
      ),
      ...standard(),
    );
    const { unmount } = render(<Pipeline role="Owner" />);
    expect(
      await screen.findByText(
        /bu çeyrek kazanılan 6 · kaybedilen 2 · kazanma oranı %75 \(tutar bazında %68\)/,
      ),
    ).toBeInTheDocument();
    expect(screen.getByText('1 açık')).toBeInTheDocument();
    unmount();

    server.use(
      http.get('*/api/quotes', () =>
        HttpResponse.json({ ...pageOf([row()], 395000, 1), figures: figures(0, 0, null, null) }),
      ),
    );
    render(<Pipeline role="Owner" />);
    expect(
      await screen.findByText(/kazanılan 0 · kaybedilen 0 · kazanma oranı — \(tutar bazında —\)/),
    ).toBeInTheDocument();
  });

  it('sends the filters to the service', async () => {
    const user = userEvent.setup();
    const asked: string[] = [];
    server.use(
      http.get('*/api/quotes', ({ request }) => {
        asked.push(new URL(request.url).search);
        return HttpResponse.json(pageOf([row()], 395000, 1));
      }),
      ...standard(),
    );
    render(<Pipeline role="Owner" />);
    await screen.findByRole('table');
    await user.selectOptions(screen.getByLabelText('Dönem:'), 'Bu çeyrek');
    await user.selectOptions(screen.getByLabelText('Sorumlu:'), 'Aslı Demir');
    await user.selectOptions(screen.getByLabelText('Durum:'), 'Kazanıldı');
    await screen.findByRole('table');
    expect(asked[0]).toBe('?state=open&period=all');
    expect(asked.at(-1)).toBe('?state=won&period=thisQuarter&responsible=u-asli&page=1');
  });

  it('hides the responsible filter for sales', async () => {
    server.use(...standard());
    render(<Pipeline role="Sales" />);
    await screen.findByRole('table');
    expect(screen.queryByLabelText('Sorumlu:')).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Sorumlu' })).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Açık tekliflerim');
    expect(screen.getByRole('button', { name: 'Yeni Teklif' })).toBeInTheDocument();
  });

  it('shows no action for finance', async () => {
    const user = userEvent.setup();
    server.use(...standard());
    render(<Pipeline role="Finance" />);
    await screen.findByRole('table');
    expect(screen.queryByRole('button', { name: 'Yeni Teklif' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Depo Otomasyon Sistemi' }));
    const panel = await screen.findByRole('complementary', { name: 'Seçili teklif' });
    await within(panel).findByText('Vega Lojistik');
    expect(within(panel).queryByRole('button')).not.toBeInTheDocument();
    expect(within(panel).queryByRole('combobox')).not.toBeInTheDocument();
  });

  it('shows the no-access page to a viewer', async () => {
    let asked = 0;
    server.use(
      http.get('*/api/*', () => {
        asked++;
        return new HttpResponse(null, { status: 403 });
      }),
    );
    render(<Pipeline role="Viewer" />);
    expect(screen.getByRole('heading', { name: 'Bu sayfaya erişiminiz yok' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Karneye dön' })).toHaveAttribute('href', '#/');
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve, 20));
    });
    expect(asked).toBe(0);
  });

  it('shows the no-access page when the service refuses', async () => {
    server.use(
      http.get('*/api/quotes', () => new HttpResponse(null, { status: 403 })),
      http.get('*/api/quotes/responsibles', () => new HttpResponse(null, { status: 403 })),
    );
    render(<Pipeline role="Owner" />);
    expect(
      await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
    ).toBeInTheDocument();
  });

  it('shows the empty state', async () => {
    server.use(...standard([], 0, 0));
    render(<Pipeline role="Owner" />);
    expect(await screen.findByRole('heading', { name: 'Henüz teklif yok' })).toBeInTheDocument();
    expect(
      screen.getByText('İlk teklifinizi açtığınızda müşterisi, tutarı ve durumu burada görünecek.'),
    ).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: 'Yeni Teklif' })).toHaveLength(2);
  });

  it('says no quote matches when filters hide every quote', async () => {
    const user = userEvent.setup();
    server.use(...standard());
    render(<Pipeline role="Owner" />);
    await screen.findByRole('table');
    server.resetHandlers(...standard([], 0, 0));
    await user.selectOptions(screen.getByLabelText('Durum:'), 'Kazanıldı');
    expect(await screen.findByText('Bu filtrelere uyan teklif yok.')).toBeInTheDocument();
    expect(screen.queryByText('Henüz teklif yok')).not.toBeInTheDocument();
  });

  it('shows the empty state without "Yeni Teklif" for finance', async () => {
    server.use(...standard([], 0, 0));
    render(<Pipeline role="Finance" />);
    await screen.findByRole('heading', { name: 'Henüz teklif yok' });
    expect(screen.queryByRole('button', { name: 'Yeni Teklif' })).not.toBeInTheDocument();
  });

  it('announces loading', async () => {
    server.use(
      http.get('*/api/quotes', () => delay('infinite')),
      ...standard(),
    );
    render(<Pipeline role="Owner" />);
    const status = screen.getByRole('status');
    expect(status).toHaveTextContent('Teklifler yükleniyor…');
    expect(status.querySelectorAll('.bar').length).toBeGreaterThan(0);
  });

  it('shows the error and recovers with Yeniden dene', async () => {
    const user = userEvent.setup();
    server.use(
      http.get('*/api/quotes', () => HttpResponse.error()),
      ...standard(),
    );
    render(<Pipeline role="Owner" />);
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Servise ulaşılamıyor');
    expect(alert).not.toHaveTextContent(/fetch|500|error/i);

    server.resetHandlers(...standard());
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('gives up after ten seconds', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    server.use(
      http.get('*/api/quotes', () => delay('infinite')),
      ...standard(),
    );
    render(<Pipeline role="Owner" />);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(9_000);
    });
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_500);
    });
    expect(await screen.findByRole('alert')).toHaveTextContent('Servise ulaşılamıyor');
  });

  it('reports a refused hand-over next to it and forgets it for the next quote', async () => {
    const user = userEvent.setup();
    server.use(
      ...standard([row(), row({ id: 'q-2', title: 'Hat Modernizasyonu' })], 790000, 2),
      http.put('*/api/quotes/:id/responsible', () => new HttpResponse(null, { status: 400 })),
    );
    render(<Pipeline role="Owner" />);
    await user.click(await screen.findByRole('button', { name: /Depo Otomasyon Sistemi/ }));
    await screen.findByText('Kerem Aydın', { exact: false });
    await user.selectOptions(screen.getByLabelText('Sorumluyu değiştir'), 'Ayşe Yılmaz');
    await user.click(screen.getByRole('button', { name: 'Devret' }));
    const panel = screen.getByRole('complementary', { name: 'Seçili teklif' });
    expect(await within(panel).findByRole('alert')).toHaveTextContent('Devir yapılamadı.');
    expect(within(panel).getByText('Vega Lojistik')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /Hat Modernizasyonu/ }));
    await within(screen.getByRole('complementary', { name: 'Seçili teklif' })).findByText(
      'Kerem Aydın',
      { exact: false },
    );
    expect(screen.queryByText(/Devir yapılamadı/)).not.toBeInTheDocument();
  });

  it('starts the hand-over choice afresh for the next quote', async () => {
    const user = userEvent.setup();
    server.use(...standard([row(), row({ id: 'q-2', title: 'Hat Modernizasyonu' })], 790000, 2));
    render(<Pipeline role="Owner" />);
    await user.click(await screen.findByRole('button', { name: /Depo Otomasyon Sistemi/ }));
    await screen.findByText('Kerem Aydın', { exact: false });
    await user.selectOptions(screen.getByLabelText('Sorumluyu değiştir'), 'Ayşe Yılmaz');
    expect(screen.getByRole('button', { name: 'Devret' })).toBeEnabled();

    await user.click(screen.getByRole('button', { name: /Hat Modernizasyonu/ }));
    await within(screen.getByRole('complementary', { name: 'Seçili teklif' })).findByText(
      'Kerem Aydın',
      {
        exact: false,
      },
    );
    expect(screen.getByLabelText('Sorumluyu değiştir')).toHaveValue('');
    expect(screen.getByRole('button', { name: 'Devret' })).toBeDisabled();
  });

  it('lets the owner hand a quote over', async () => {
    const user = userEvent.setup();
    let body: unknown = null;
    server.use(
      ...standard(),
      http.put('*/api/quotes/:id/responsible', async ({ request }) => {
        body = await request.json();
        return new HttpResponse(null, { status: 204 });
      }),
    );
    render(<Pipeline role="Owner" />);
    await user.click(await screen.findByRole('button', { name: 'Depo Otomasyon Sistemi' }));
    await screen.findByText('Kerem Aydın', { exact: false });
    await user.selectOptions(screen.getByLabelText('Sorumluyu değiştir'), 'Ayşe Yılmaz');
    await user.click(screen.getByRole('button', { name: 'Devret' }));
    await vi.waitFor(() => expect(body).toEqual({ responsibleUserId: 'u-ayse' }));
    expect(detail.quote.responsibleUserId).toBe('u-asli');
  });

  it('shows the job number on a won quote (spec 0007, AC-1)', async () => {
    server.use(
      ...standard(
        [
          row({ state: 'Won', jobId: 'j-1', jobNumber: 'İŞ-0001' }),
          row({ id: 'q-2', state: 'Won' }),
        ],
        0,
        0,
      ),
    );
    render(<Pipeline role="Owner" />);

    const link = await screen.findByRole('link', { name: 'İŞ-0001' });
    expect(link).toHaveAttribute('href', '#/isler/j-1');
    expect(screen.getAllByRole('link', { name: /^İŞ-/ })).toHaveLength(1);
  });
});
