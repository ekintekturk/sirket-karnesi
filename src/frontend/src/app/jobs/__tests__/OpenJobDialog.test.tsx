import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { QuoteDetail } from '../../quotes/QuoteDetail';
import { detail, people, row } from '../../quotes/__tests__/world';
import { OpenJobDialog, type JobSource } from '../OpenJobDialog';
import { noHistory } from './world';

const server = setupServer(...noHistory);
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const december = { year: 2026, month: 12 };
const fromQuote: JobSource = {
  kind: 'quote',
  quoteId: 'q-42',
  number: 'TKF-2026-0042',
  revision: 2,
  amount: 1_100_000,
  title: 'Depo Otomasyon Sistemi',
  customerName: 'Vega Lojistik',
};

function open(source: JobSource = fromQuote) {
  const opened = vi.fn();
  const closed = vi.fn();
  render(<OpenJobDialog source={source} current={december} onOpened={opened} onClose={closed} />);
  return { user: userEvent.setup(), dialog: screen.getByRole('dialog'), opened, closed };
}

const previewRows = (dialog: HTMLElement) =>
  within(within(dialog).getByRole('table', { name: 'Gelir satırlarının önizlemesi' }))
    .getAllByRole('row')
    .slice(1)
    .map((r) => r.textContent);

describe('Job dialog (spec 0007, R1, R2, R4, AC-1, AC-11)', () => {
  it('opens a job from a won quote at its fixed amount, with a preview that follows the template', async () => {
    let body: unknown = null;
    server.use(
      http.post('*/api/quotes/:id/job', async ({ request, params }) => {
        body = { id: params.id, ...((await request.json()) as object) };
        return HttpResponse.json({ id: 'j-9', number: 'İŞ-0009' }, { status: 201 });
      }),
    );
    const { user, dialog, opened } = open();

    expect(within(dialog).getByRole('heading', { name: 'İş aç' })).toBeInTheDocument();
    expect(dialog).toHaveTextContent('TKF-2026-0042 · Vega Lojistik · KAZANILDI · son revizyon R2');
    expect(dialog).toHaveTextContent('₺1.100.000');
    expect(dialog).toHaveTextContent('Son revizyonun tutarı; değiştirilemez');
    expect(within(dialog).queryByRole('radio', { name: /Aylık tekrarlı/ })).not.toBeInTheDocument();
    expect(within(dialog).getByLabelText('İş başlığı')).toHaveValue('Depo Otomasyon Sistemi');
    expect(previewRows(dialog)).toEqual([
      'Aralık 2026₺366.666,67',
      'Ocak 2027₺366.666,67',
      'Şubat 2027₺366.666,66',
      'Toplam₺1.100.000',
    ]);

    await user.click(within(dialog).getByRole('radio', { name: /Tek seferlik/ }));
    expect(previewRows(dialog)).toEqual(['Aralık 2026₺1.100.000', 'Toplam₺1.100.000']);
    await user.click(within(dialog).getByRole('radio', { name: /Eşit taksit/ }));
    await user.clear(within(dialog).getByLabelText('Taksit sayısı'));
    await user.type(within(dialog).getByLabelText('Taksit sayısı'), '5');
    await user.selectOptions(within(dialog).getByLabelText('Başlangıç ayı'), '2026-9');
    await user.clear(within(dialog).getByLabelText('İş başlığı'));
    await user.type(within(dialog).getByLabelText('İş başlığı'), 'Liman Otomasyon Projesi');
    expect(previewRows(dialog)[0]).toBe('Eylül 2026₺220.000');
    await user.click(within(dialog).getByRole('button', { name: 'İşi aç' }));

    expect(opened).toHaveBeenCalledWith('j-9');
    expect(body).toEqual({
      id: 'q-42',
      title: 'Liman Otomasyon Projesi',
      startYear: 2026,
      startMonth: 9,
      template: {
        kind: 'EqualInstallments',
        installments: 5,
        monthlyAmount: null,
        endYear: null,
        endMonth: null,
      },
    });
  });

  it('offers start months from 12 back to 24 ahead', () => {
    const { dialog } = open();
    const options = within(within(dialog).getByLabelText('Başlangıç ayı')).getAllByRole('option');
    expect(options).toHaveLength(37);
    expect(options[0]).toHaveTextContent('Aralık 2025');
    expect(options[36]).toHaveTextContent('Aralık 2028');
    expect(within(dialog).getByLabelText('Başlangıç ayı')).toHaveValue('2026-12');
  });

  it('announces the already-opened refusal', async () => {
    server.use(http.post('*/api/quotes/:id/job', () => new HttpResponse(null, { status: 409 })));
    const { user, dialog, opened } = open();

    await user.click(within(dialog).getByRole('button', { name: 'İşi aç' }));
    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      'Bu teklif için zaten bir iş açılmış.',
    );
    expect(opened).not.toHaveBeenCalled();
  });

  it('shows field errors and sends nothing', async () => {
    let calls = 0;
    server.use(
      http.post('*/api/quotes/:id/job', () => {
        calls += 1;
        return HttpResponse.json({ id: 'j-9', number: 'İŞ-0009' }, { status: 201 });
      }),
    );
    const { user, dialog } = open();

    await user.clear(within(dialog).getByLabelText('İş başlığı'));
    await user.clear(within(dialog).getByLabelText('Taksit sayısı'));
    await user.type(within(dialog).getByLabelText('Taksit sayısı'), '1');
    expect(within(dialog).getByText('Önizleme için bilgileri tamamlayın.')).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'İşi aç' }));

    expect(within(dialog).getByLabelText('İş başlığı')).toHaveAccessibleDescription(
      'İş başlığı girin (en çok 200 karakter).',
    );
    expect(within(dialog).getByLabelText('Taksit sayısı')).toHaveAccessibleDescription(
      'Taksit sayısı 2 ile 60 arasında olmalı.',
    );
    expect(calls).toBe(0);
  });

  it('refuses a monthly end before the start for a job without a quote', async () => {
    const { user, dialog } = open({ kind: 'direct', people });

    expect(within(dialog).getByRole('heading', { name: 'Yeni İş' })).toBeInTheDocument();
    await user.click(within(dialog).getByRole('radio', { name: /Aylık tekrarlı/ }));
    expect(
      within(dialog).queryByLabelText('Sözleşme tutarı (₺, KDV hariç)'),
    ).not.toBeInTheDocument();
    await user.type(within(dialog).getByLabelText('Aylık tutar (₺)'), '25000');
    await user.selectOptions(within(dialog).getByLabelText('Başlangıç ayı'), '2027-1');
    await user.selectOptions(within(dialog).getByLabelText(/Bitiş ayı/), '2026-12');
    await user.click(within(dialog).getByRole('button', { name: 'İşi aç' }));

    expect(
      within(dialog).getByText('Bitiş ayı başlangıç ayından önce olamaz.'),
    ).toBeInTheDocument();
    expect(within(dialog).getByText('Müşteri seçin ya da oluşturun.')).toBeInTheDocument();
    expect(within(dialog).getByText('Sorumlu seçin.')).toBeInTheDocument();

    await user.selectOptions(within(dialog).getByLabelText(/Bitiş ayı/), '2027-6');
    expect(previewRows(dialog)).toHaveLength(7);
    expect(previewRows(dialog).at(-1)).toBe('Toplam₺150.000');
  });

  it('can be completed with the keyboard alone', async () => {
    server.use(
      http.post('*/api/quotes/:id/job', () =>
        HttpResponse.json({ id: 'j-9', number: 'İŞ-0009' }, { status: 201 }),
      ),
    );
    const { user, opened } = open();

    expect(screen.getByLabelText('İş başlığı')).toHaveFocus();
    await user.keyboard('{End} 2');
    await user.tab();
    await user.keyboard('{ArrowUp}');
    await user.tab();
    await user.keyboard('{Enter}');

    expect(opened).toHaveBeenCalledWith('j-9');
  });

  it('closes with Escape', async () => {
    const { user, closed } = open();
    await user.keyboard('{Escape}');
    expect(closed).toHaveBeenCalled();
  });
});

describe('From the quote detail (spec 0007, AC-2)', () => {
  function serveQuote() {
    let state = 'Sent';
    server.use(
      http.get('*/api/quotes/:id', () =>
        HttpResponse.json({ ...detail, quote: row({ state }), version: 7, result: null }),
      ),
      http.post('*/api/quotes/:id/close', () => {
        state = 'Won';
        return HttpResponse.json({ version: 8 });
      }),
    );
  }

  it('goes on to the job dialog after Kazanıldı', async () => {
    const user = userEvent.setup();
    serveQuote();
    render(
      <QuoteDetail
        id="q-1"
        role="Owner"
        people={people}
        onChanged={vi.fn()}
        thisMonth={december}
      />,
    );

    await user.click(await screen.findByRole('button', { name: 'Sonuçlandır' }));
    const closing = screen.getByRole('dialog', { name: 'Teklifi sonuçlandır' });
    await user.click(within(closing).getByRole('radio', { name: /Kazanıldı/ }));
    await user.click(within(closing).getByRole('button', { name: 'Sonuçlandır' }));

    expect(await screen.findByRole('dialog', { name: 'İş aç' })).toBeInTheDocument();
  });

  it('keeps İş aç after the dialog is left', async () => {
    const user = userEvent.setup();
    serveQuote();
    render(
      <QuoteDetail
        id="q-1"
        role="Owner"
        people={people}
        onChanged={vi.fn()}
        thisMonth={december}
      />,
    );

    await user.click(await screen.findByRole('button', { name: 'Sonuçlandır' }));
    const closing = screen.getByRole('dialog', { name: 'Teklifi sonuçlandır' });
    await user.click(within(closing).getByRole('radio', { name: /Kazanıldı/ }));
    await user.click(within(closing).getByRole('button', { name: 'Sonuçlandır' }));
    const job = await screen.findByRole('dialog', { name: 'İş aç' });
    await user.click(within(job).getByRole('button', { name: 'Vazgeç' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'İş aç' })).toBeInTheDocument();
  });

  it('offers İş aç to the Owner only, and the job number once there is a job', async () => {
    server.use(
      http.get('*/api/quotes/:id', () =>
        HttpResponse.json({ ...detail, quote: row({ state: 'Won' }), version: 8, result: null }),
      ),
    );
    const { unmount } = render(
      <QuoteDetail id="q-1" role="Sales" people={people} onChanged={vi.fn()} />,
    );
    await screen.findByText('Depo Otomasyon Sistemi');
    expect(screen.queryByRole('button', { name: 'İş aç' })).not.toBeInTheDocument();
    unmount();

    server.use(
      http.get('*/api/quotes/:id', () =>
        HttpResponse.json({
          ...detail,
          quote: row({ state: 'Won', jobId: 'j-1', jobNumber: 'İŞ-0001' }),
          version: 8,
          result: null,
        }),
      ),
    );
    render(<QuoteDetail id="q-1" role="Owner" people={people} onChanged={vi.fn()} />);
    expect(await screen.findByRole('link', { name: 'İş: İŞ-0001' })).toHaveAttribute(
      'href',
      '#/isler/j-1',
    );
    expect(screen.queryByRole('button', { name: 'İş aç' })).not.toBeInTheDocument();
  });
});
