import { render, screen, within } from '@testing-library/react';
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

const sent = { ...detail, quote: row({ state: 'Sent' }), version: 2, result: null };

async function openDialog() {
  const user = userEvent.setup();
  server.use(http.get('*/api/quotes/:id', () => HttpResponse.json(sent)));
  const changed = vi.fn();
  render(<QuoteDetail id="q-1" role="Sales" people={people} onChanged={changed} />);
  await user.click(await screen.findByRole('button', { name: 'Revizyon ekle' }));
  return { user, changed, dialog: screen.getByRole('dialog', { name: 'Revizyon ekle' }) };
}

describe('ReviseDialog (spec 0006)', () => {
  it('adds a revision from the dialog', async () => {
    let body: unknown = null;
    server.use(
      http.post('*/api/quotes/:id/revisions', async ({ request }) => {
        body = await request.json();
        return HttpResponse.json({ version: 3 });
      }),
    );
    const { user, changed, dialog } = await openDialog();

    expect(within(dialog).getByText('Revizyon: R1 — otomatik')).toBeInTheDocument();
    expect(within(dialog).getByText(/REVİZYONDA olur/)).toBeInTheDocument();
    await user.type(within(dialog).getByLabelText('Yeni tutar (₺)'), '380.000');
    await user.click(within(dialog).getByRole('button', { name: 'Revizyonu ekle' }));

    expect(body).toEqual({ amount: 380000, scopeNote: '60 gün teslim', version: 2 });
    expect(changed).toHaveBeenCalled();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('shows field errors at their fields and saves nothing', async () => {
    const posted = vi.fn();
    server.use(http.post('*/api/quotes/:id/revisions', posted));
    const { user, dialog } = await openDialog();
    const amount = within(dialog).getByLabelText('Yeni tutar (₺)');

    await user.click(within(dialog).getByRole('button', { name: 'Revizyonu ekle' }));
    expect(amount).toHaveAccessibleDescription("Tutar girin; 0'dan büyük olmalı.");

    await user.type(amount, '395.000');
    await user.click(within(dialog).getByRole('button', { name: 'Revizyonu ekle' }));
    expect(amount).toHaveAccessibleDescription('Tutar ya da kapsam notu değişmeli.');
    expect(posted).not.toHaveBeenCalled();
  });

  it('keeps focus inside and closes with Escape', async () => {
    const { user, dialog } = await openDialog();

    expect(dialog).toContainElement(document.activeElement as HTMLElement);
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});
