import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { delay, http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { people } from '../../quotes/__tests__/world';
import { Jobs } from '../Jobs';
import { jobPage, jobRow } from './world';

const server = setupServer();
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const december = { year: 2026, month: 12 };
const rows = [
  jobRow({
    id: 'j-2',
    number: 'İŞ-0002',
    title: 'Aylık Bakım Desteği',
    quoteId: null,
    quoteNumber: null,
    contractAmount: 150_000,
    remaining: 150_000,
  }),
  jobRow(),
];

function serve(page: object = jobPage(rows)) {
  const asked: URL[] = [];
  server.use(
    http.get('*/api/jobs', ({ request }) => {
      asked.push(new URL(request.url));
      return HttpResponse.json(page);
    }),
    http.get('*/api/quotes/responsibles', () => HttpResponse.json(people)),
  );
  return asked;
}

describe('Jobs list (spec 0007, R6, AC-8, AC-11)', () => {
  it('shows the header figures, the columns and the rows to the Owner', async () => {
    serve();
    render(<Jobs role="Owner" current={december} />);

    expect(
      await screen.findByRole('heading', { name: 'Aktif işler — ₺1,25 Mn' }),
    ).toBeInTheDocument();
    expect(
      screen.getByText('2 aktif iş · bu ay planlanan ₺220 bin · geciken ₺660 bin'),
    ).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'İşler' });
    expect(
      within(table)
        .getAllByRole('columnheader')
        .map((h) => h.textContent),
    ).toEqual(['İş', 'Müşteri', 'Sözleşme', 'Durum', 'Tahsil edilen', 'Kalan', 'Sorumlu']);
    const [first, second] = within(table).getAllByRole('row').slice(1);
    expect(within(table).getByRole('link', { name: 'Aylık Bakım Desteği' })).toHaveAttribute(
      'href',
      '#/isler/j-2',
    );
    expect(first).toHaveTextContent('İŞ-0002 · teklifsiz');
    expect(second).toHaveTextContent('İŞ-0001 · TKF-2026-0028');
    expect(second).toHaveTextContent('₺1,1 Mn');
    expect(second).toHaveTextContent('AKTİF');
    expect(second).toHaveTextContent('₺0');
    expect(screen.getByRole('button', { name: 'Yeni İş' })).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Sorumlu:' })).toBeInTheDocument();
  });

  it('shows Sales its own jobs read only, without the filter and the responsible column', async () => {
    const asked = serve();
    render(<Jobs role="Sales" current={december} />);

    expect(
      await screen.findByRole('heading', { name: 'Aktif işlerim — ₺1,25 Mn' }),
    ).toBeInTheDocument();
    expect(screen.getByText(/salt okunur/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yeni İş' })).not.toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Sorumlu:' })).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Sorumlu' })).not.toBeInTheDocument();
    expect(asked[0]?.searchParams.get('responsible')).toBeNull();
  });

  it('lets Finance filter by responsible but not open a job', async () => {
    const user = userEvent.setup();
    const asked = serve();
    render(<Jobs role="Finance" current={december} />);

    await screen.findByRole('table', { name: 'İşler' });
    expect(screen.queryByRole('button', { name: 'Yeni İş' })).not.toBeInTheDocument();
    const filter = screen.getByRole('combobox', { name: 'Sorumlu:' });
    await screen.findByRole('option', { name: 'Aslı Demir' });
    await user.selectOptions(filter, 'u-asli');
    await screen.findByRole('table', { name: 'İşler' });
    expect(asked.at(-1)?.searchParams.get('responsible')).toBe('u-asli');
  });

  it('shows the empty list with its text and the Owner its button', async () => {
    serve(jobPage([], { activeTotal: 0, plannedThisMonth: 0, overdue: 0 }));
    render(<Jobs role="Owner" current={december} />);

    expect(await screen.findByRole('heading', { name: 'Henüz iş yok' })).toBeInTheDocument();
    expect(screen.getByText(/Kazanılan bir teklifin detayından “İş aç” ile/)).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: 'Yeni İş' })).toHaveLength(2);
  });

  it('shows loading, then an error with Yeniden dene that asks again', async () => {
    const user = userEvent.setup();
    let calls = 0;
    server.use(
      http.get('*/api/jobs', async () => {
        calls += 1;
        await delay(50);
        return calls === 1
          ? new HttpResponse(null, { status: 500 })
          : HttpResponse.json(jobPage(rows));
      }),
      http.get('*/api/quotes/responsibles', () => HttpResponse.json(people)),
    );
    render(<Jobs role="Owner" current={december} />);

    expect(screen.getByRole('status')).toHaveTextContent('İşler yükleniyor…');
    const alert = await screen.findByRole('alert');
    await user.click(within(alert).getByRole('button', { name: 'Yeniden dene' }));
    expect(await screen.findByRole('table', { name: 'İşler' })).toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it('shows the Viewer the no-access page without asking the service', async () => {
    const asked = serve();
    render(<Jobs role="Viewer" current={december} />);

    expect(screen.getByRole('heading', { name: 'Bu sayfaya erişiminiz yok' })).toBeInTheDocument();
    expect(
      screen.getByText(
        'İşler ve Gelir, Görüntüleyici rolüne kapalı. Erişim gerekiyorsa kurum yöneticinize başvurun.',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Karneye dön' })).toHaveAttribute('href', '#/');
    await new Promise((r) => setTimeout(r, 20));
    expect(asked).toHaveLength(0);
  });

  it('shows the no-access page when the service refuses', async () => {
    server.use(http.get('*/api/jobs', () => new HttpResponse(null, { status: 403 })));
    render(<Jobs role="Sales" current={december} />);
    expect(
      await screen.findByRole('heading', { name: 'Bu sayfaya erişiminiz yok' }),
    ).toBeInTheDocument();
  });

  it('pages by fifty', async () => {
    const user = userEvent.setup();
    const asked = serve(jobPage(rows, { totalRows: 51 }));
    render(<Jobs role="Owner" current={december} />);

    expect(await screen.findByText('Sayfa 1 / 2')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Sonraki' }));
    expect(await screen.findByText('Sayfa 2 / 2')).toBeInTheDocument();
    expect(asked.at(-1)?.searchParams.get('page')).toBe('2');
  });
});
