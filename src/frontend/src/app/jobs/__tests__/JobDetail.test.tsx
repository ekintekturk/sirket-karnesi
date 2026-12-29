import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { JobDetail } from '../JobDetail';
import { directDetail, jobDetail, noHistory } from './world';

const server = setupServer(...noHistory);
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const show = (answer: object, role = 'Owner') => {
  server.use(http.get('*/api/jobs/:id', () => HttpResponse.json(answer)));
  render(<JobDetail id="j-1" role={role} />);
};

describe('Job detail (spec 0007, R5, R7, AC-8)', () => {
  it('shows the source quote, the plan with overdue lines and the totals row', async () => {
    show(jobDetail);

    expect(
      await screen.findByRole('heading', { name: 'Liman Otomasyon Projesi' }),
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'TKF-2026-0028' })).toHaveAttribute(
      'href',
      '#/teklifler',
    );
    expect(
      screen.getByText(
        /\(R1, ₺1\.100\.000\) → sözleşme ₺1\.100\.000 · Vega Liman İşletmesi · Sorumlu: Aslı Demir/,
      ),
    ).toBeInTheDocument();
    const plan = screen.getByRole('table', { name: 'Gelir planı' });
    const rows = within(plan).getAllByRole('row');
    expect(
      within(plan)
        .getAllByRole('columnheader')
        .map((h) => h.textContent),
    ).toEqual(['Dönem', 'Planlanan', 'Durum', 'Tahsilat tarihi', 'Not', 'İşlem']);
    expect(rows[1]).toHaveTextContent('Eylül 2026₺220.000GECİKTİ · 88 gün——Tahsil et');
    expect(rows[4]).toHaveTextContent('Aralık 2026₺220.000BEKLİYOR——Tahsil et');
    expect(rows[6]).toHaveTextContent('Tahsil edilen ₺0 · geciken ₺660.000 · kalan ₺1.100.000');
  });

  it('shows the job card with the template in words and this quarter by month', async () => {
    show(jobDetail);

    const info = await screen.findByRole('complementary', { name: 'İş bilgisi' });
    expect(info).toHaveTextContent('AKTİF');
    expect(info).toHaveTextContent('₺1.100.000 (KDV hariç)');
    expect(info).toHaveTextContent('BaşlangıçEylül 2026');
    expect(info).toHaveTextContent('Dağıtım5 eşit taksit');
    expect(info).toHaveTextContent('Bu çeyreğe katkı (Ç4 2026)₺660.000 planlı');
    expect(info).toHaveTextContent(
      'Ekim 2026₺220.000 · gecikti · 57 günKasım 2026₺220.000 · gecikti · 27 günAralık 2026₺220.000 · planlı',
    );
    expect(
      screen.getByRole('heading', { name: 'Gelir planı — aylara dağılım (5 eşit taksit)' }),
    ).toBeInTheDocument();
  });

  it('shows a job without a quote, kuruş and the monthly template', async () => {
    show(directDetail);

    expect(await screen.findByText(/^Teklifsiz iş · Vega Liman İşletmesi/)).toBeInTheDocument();
    expect(screen.getAllByText('₺33.333,34').length).toBeGreaterThan(0);
    expect(screen.getByRole('complementary', { name: 'İş bilgisi' })).toHaveTextContent(
      'Aylık tekrarlı · bitiş Haziran 2027',
    );
    expect(screen.getByText('Bu çeyrekte satır yok.')).toBeInTheDocument();
  });

  it('offers Yeniden dene and the way back when the job cannot be read', async () => {
    const user = userEvent.setup();
    let calls = 0;
    server.use(
      http.get('*/api/jobs/:id', () => {
        calls += 1;
        // Spec 0008, R11: a 404 is the not-found state now; the error state is for a failure.
        return calls === 1 ? new HttpResponse(null, { status: 500 }) : HttpResponse.json(jobDetail);
      }),
    );
    render(<JobDetail id="j-1" role="Sales" />);

    const alert = await screen.findByRole('alert');
    expect(within(alert).getByRole('link', { name: 'İşler ve Gelir’e dön' })).toHaveAttribute(
      'href',
      '#/isler',
    );
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(
      await screen.findByRole('heading', { name: 'Liman Otomasyon Projesi' }),
    ).toBeInTheDocument();
  });

  it('says the job was not found, with the way back, when the address answers 404 (spec 0008, AC-11)', async () => {
    server.use(http.get('*/api/jobs/:id', () => new HttpResponse(null, { status: 404 })));
    render(<JobDetail id="j-9" role="Sales" />);

    const panel = await screen.findByRole('region', { name: 'İş bulunamadı' });
    expect(panel).toHaveTextContent('Bu iş yok ya da görme yetkiniz yok.');
    expect(within(panel).getByRole('link', { name: 'İşler ve Gelir’e dön' })).toHaveAttribute(
      'href',
      '#/isler',
    );
    expect(screen.queryByRole('button', { name: 'Yeniden dene' })).not.toBeInTheDocument();
    expect(screen.queryByText(/sunucuya bağlanamıyoruz/)).not.toBeInTheDocument();
  });
});
