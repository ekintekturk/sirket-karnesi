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

async function openDialog(state: string) {
  const user = userEvent.setup();
  server.use(
    http.get('*/api/quotes/:id', () =>
      HttpResponse.json({ ...detail, quote: row({ state }), version: 7, result: null }),
    ),
  );
  render(<QuoteDetail id="q-1" role="Owner" people={people} onChanged={vi.fn()} />);
  await user.click(await screen.findByRole('button', { name: 'Sonuçlandır' }));
  return { user, dialog: screen.getByRole('dialog', { name: 'Teklifi sonuçlandır' }) };
}

describe('CloseDialog (spec 0006)', () => {
  it('asks a reason only for Kaybedildi', async () => {
    let body: unknown = null;
    server.use(
      http.post('*/api/quotes/:id/close', async ({ request }) => {
        body = await request.json();
        return HttpResponse.json({ version: 8 });
      }),
    );
    const { user, dialog } = await openDialog('Sent');

    expect(within(dialog).queryByRole('group', { name: 'Kayıp nedeni (zorunlu)' })).toBeNull();
    await user.click(within(dialog).getByRole('radio', { name: /Kaybedildi/ }));
    const reasons = within(dialog).getByRole('group', { name: 'Kayıp nedeni (zorunlu)' });
    await user.click(within(dialog).getByRole('button', { name: 'Sonuçlandır' }));
    expect(await within(reasons).findByRole('alert')).toHaveTextContent('Kayıp nedenini seçin.');
    expect(body).toBeNull();

    await user.click(within(reasons).getByRole('radio', { name: 'Rakip' }));
    await user.type(within(dialog).getByLabelText('Not (isteğe bağlı)'), 'kısa teslim');
    await user.click(within(dialog).getByRole('button', { name: 'Sonuçlandır' }));
    expect(body).toEqual({
      outcome: 'Lost',
      reason: 'Competitor',
      note: 'kısa teslim',
      version: 7,
    });
  });

  it('sends no reason for Kazanıldı', async () => {
    let body: unknown = null;
    server.use(
      http.post('*/api/quotes/:id/close', async ({ request }) => {
        body = await request.json();
        return HttpResponse.json({ version: 8 });
      }),
    );
    const { user, dialog } = await openDialog('Revising');

    expect(within(dialog).getByText(/Sonuç kesindir/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole('button', { name: 'Sonuçlandır' }));
    expect(body).toEqual({ outcome: 'Won', reason: null, note: null, version: 7 });
  });

  it('offers only Vazgeçildi for a draft', async () => {
    const { dialog } = await openDialog('Draft');

    const choices = within(dialog).getAllByRole('radio');
    expect(choices).toHaveLength(1);
    expect(choices[0]).toHaveAccessibleName(/Vazgeçildi/);
  });

  it('refuses a note over 500 characters, keeps focus and closes with Escape', async () => {
    const posted = vi.fn();
    server.use(http.post('*/api/quotes/:id/close', posted));
    const { user, dialog } = await openDialog('Sent');

    expect(dialog).toContainElement(document.activeElement as HTMLElement);
    const note = within(dialog).getByLabelText('Not (isteğe bağlı)');
    await user.click(note);
    await user.paste('n'.repeat(501));
    await user.click(within(dialog).getByRole('button', { name: 'Sonuçlandır' }));
    expect(note).toHaveAccessibleDescription('Not en çok 500 karakter olabilir.');
    expect(posted).not.toHaveBeenCalled();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});
