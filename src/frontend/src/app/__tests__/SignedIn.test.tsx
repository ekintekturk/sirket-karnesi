import { render, screen, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { SignedIn } from '../SignedIn';

const server = setupServer();
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

describe('SignedIn', () => {
  it.each([
    ['Owner', 'Sahip'],
    ['Sales', 'Satış'],
    ['Finance', 'Finans'],
    ['Viewer', 'Görüntüleyici'],
  ])('shows the name and the Turkish role label of a %s in the header', async (role, label) => {
    server.use(
      http.get('*/api/scorecard', () =>
        HttpResponse.json({
          organizationName: 'Örnek Mühendislik A.Ş.',
          userName: 'Deniz Kaya',
          role,
          year: 2026,
          month: 12,
          isEmpty: true,
        }),
      ),
    );
    render(<SignedIn signOut={() => undefined} />);
    const header = screen.getByRole('banner');
    expect(await within(header).findByText('Deniz Kaya')).toBeInTheDocument();
    expect(within(header).getByText(label)).toBeInTheDocument();
    expect(within(header).getByText('DK')).toBeInTheDocument();
    expect(document.querySelector('.sidebar-foot')).toHaveTextContent('Örnek Mühendislik A.Ş.');
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Örnek Mühendislik A.Ş.');
  });

  it('opens the pipeline whatever the scorecard holds', async () => {
    window.location.hash = '#/teklifler';
    server.use(
      http.get('*/api/scorecard', () =>
        HttpResponse.json({
          organizationName: 'Örnek Mühendislik A.Ş.',
          userName: 'Ayşe Yılmaz',
          role: 'Owner',
          year: 2026,
          month: 12,
          isEmpty: false,
        }),
      ),
      http.get('*/api/quotes', () =>
        HttpResponse.json({
          rows: [],
          openTotal: 0,
          openCount: 0,
          totalRows: 0,
          page: null,
          pageSize: 50,
        }),
      ),
      http.get('*/api/quotes/responsibles', () => HttpResponse.json([])),
    );
    render(<SignedIn signOut={() => undefined} />);
    expect(await screen.findByRole('heading', { name: 'Henüz teklif yok' })).toBeInTheDocument();
    window.location.hash = '';
  });

  it('opens the pipeline at its address and follows the menu back', async () => {
    window.location.hash = '#/teklifler';
    server.use(
      http.get('*/api/scorecard', () =>
        HttpResponse.json({
          organizationName: 'Örnek Mühendislik A.Ş.',
          userName: 'Aslı Demir',
          role: 'Sales',
          year: 2026,
          month: 12,
          isEmpty: true,
        }),
      ),
      http.get('*/api/quotes', () =>
        HttpResponse.json({
          rows: [],
          openTotal: 0,
          openCount: 0,
          totalRows: 0,
          page: null,
          pageSize: 50,
        }),
      ),
    );
    render(<SignedIn signOut={() => undefined} />);
    expect(await screen.findByRole('heading', { name: 'Henüz teklif yok' })).toBeInTheDocument();
    expect(within(screen.getByRole('banner')).getByText('Teklif Hattı')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Açık tekliflerim');

    window.location.hash = '#/';
    window.dispatchEvent(new HashChangeEvent('hashchange'));
    expect(await screen.findByText('Henüz karne verisi yok')).toBeInTheDocument();
    window.location.hash = '';
  });
});
