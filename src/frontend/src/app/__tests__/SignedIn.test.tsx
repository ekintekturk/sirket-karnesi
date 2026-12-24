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
});
