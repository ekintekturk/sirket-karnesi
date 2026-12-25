import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { Pipeline } from '../Pipeline';
import { pageOf, row, standard } from './world';

const server = setupServer();
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const vega = { id: 'c-1', name: 'Vega Lojistik', contact: 'Kerem Aydın', tags: ['lojistik'] };

async function openDialog(role = 'Owner') {
  const user = userEvent.setup();
  render(<Pipeline role={role} />);
  const [newQuote] = await screen.findAllByRole('button', { name: 'Yeni Teklif' });
  if (!newQuote) {
    throw new Error('No "Yeni Teklif" button.');
  }
  await user.click(newQuote);
  return { user, dialog: screen.getByRole('dialog', { name: 'Yeni Teklif' }) };
}

describe('NewQuoteDialog', () => {
  it('opens a quote and selects it in the pipeline', async () => {
    let sent: unknown = null;
    let opened = false;
    server.use(
      http.get('*/api/quotes', () =>
        HttpResponse.json(opened ? pageOf([row({ id: 'q-new' })], 395000, 1) : pageOf([], 0, 0)),
      ),
      http.get('*/api/customers', () => HttpResponse.json([vega])),
      http.post('*/api/quotes', async ({ request }) => {
        sent = await request.json();
        opened = true;
        return HttpResponse.json({ id: 'q-new', number: 'TKF-2026-0044' }, { status: 201 });
      }),
      ...standard(),
    );
    const { user, dialog } = await openDialog();

    expect(within(dialog).getByLabelText('Müşteri')).toHaveFocus();
    await user.type(within(dialog).getByLabelText('Müşteri'), 'vega');
    await user.click(await within(dialog).findByRole('button', { name: /Vega Lojistik/ }));
    await user.type(within(dialog).getByLabelText('Teklif başlığı'), 'Depo Otomasyon Sistemi');
    await user.type(within(dialog).getByLabelText('Tutar (₺, KDV hariç)'), '395.000');
    await user.type(within(dialog).getByLabelText('Kapsam notu (R0)'), '60 gün teslim');
    await user.click(within(dialog).getByRole('button', { name: 'Teklifi aç' }));

    expect(await screen.findByRole('complementary', { name: 'Seçili teklif' })).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(sent).toEqual({
      customerId: 'c-1',
      title: 'Depo Otomasyon Sistemi',
      amount: 395000,
      scopeNote: '60 gün teslim',
      responsibleUserId: null,
    });
    expect(screen.getByRole('button', { name: /Depo Otomasyon Sistemi.*seçili/ })).toHaveAttribute(
      'aria-current',
      'true',
    );
  });

  it('creates a customer in place', async () => {
    let created: unknown = null;
    server.use(
      http.get('*/api/customers', () => HttpResponse.json([])),
      http.post('*/api/customers', async ({ request }) => {
        created = await request.json();
        return HttpResponse.json(
          { id: 'c-9', name: 'Doruk Gıda', contact: '0212 555 01 41', tags: ['gıda', 'İzmir'] },
          { status: 201 },
        );
      }),
      ...standard(),
    );
    const { user, dialog } = await openDialog();
    await user.type(within(dialog).getByLabelText('Müşteri'), 'Doruk Gıda');
    await user.click(
      await within(dialog).findByRole('button', {
        name: '+ “Doruk Gıda” adıyla yeni müşteri oluştur',
      }),
    );

    const form = screen.getByRole('dialog', { name: 'Yeni müşteri' });
    expect(within(form).getByLabelText('Unvan')).toHaveValue('Doruk Gıda');
    await user.type(within(form).getByLabelText('İletişim'), '0212 555 01 41');
    await user.type(within(form).getByLabelText('Etiketler'), 'gıda, İzmir, gıda');
    await user.click(within(form).getByRole('button', { name: 'Müşteriyi oluştur' }));

    expect(created).toEqual({
      name: 'Doruk Gıda',
      contact: '0212 555 01 41',
      tags: ['gıda', 'İzmir'],
    });
    const back = await screen.findByRole('dialog', { name: 'Yeni Teklif' });
    expect(within(back).getByLabelText('Müşteri')).toHaveValue('Doruk Gıda');
  });

  it('offers the existing customer for a duplicate name', async () => {
    server.use(
      http.get('*/api/customers', () => HttpResponse.json([])),
      http.post('*/api/customers', () => HttpResponse.json(vega, { status: 409 })),
      ...standard(),
    );
    const { user, dialog } = await openDialog();
    await user.type(within(dialog).getByLabelText('Müşteri'), 'VEGA LOJİSTİK');
    await user.click(await within(dialog).findByRole('button', { name: /yeni müşteri oluştur/ }));
    const form = screen.getByRole('dialog', { name: 'Yeni müşteri' });
    await user.click(within(form).getByRole('button', { name: 'Müşteriyi oluştur' }));

    expect(await within(form).findByRole('alert')).toHaveTextContent(
      'Bu unvanla bir müşteri zaten var. Var olanı seçin.',
    );
    expect(within(form).getByLabelText('Unvan')).toHaveAttribute('aria-invalid', 'true');
    await user.click(within(form).getByRole('button', { name: 'Var olanı seç: Vega Lojistik' }));
    const back = await screen.findByRole('dialog', { name: 'Yeni Teklif' });
    expect(within(back).getByLabelText('Müşteri')).toHaveValue('Vega Lojistik');
  });

  it('offers the existing card in the footer', async () => {
    server.use(
      http.get('*/api/customers', () => HttpResponse.json([])),
      http.post('*/api/customers', () => HttpResponse.json(vega, { status: 409 })),
      ...standard(),
    );
    const { user, dialog } = await openDialog();
    await user.type(within(dialog).getByLabelText('Müşteri'), 'Vega Lojistik');
    await user.click(await within(dialog).findByRole('button', { name: /yeni müşteri oluştur/ }));
    const form = screen.getByRole('dialog', { name: 'Yeni müşteri' });
    await user.click(within(form).getByRole('button', { name: 'Müşteriyi oluştur' }));

    const offer = await within(form).findByRole('button', { name: 'Var olanı seç: Vega Lojistik' });
    const footer = within(form).getByRole('button', { name: 'Vazgeç' }).parentElement;
    expect(footer).toContainElement(offer);
    expect(footer).toContainElement(
      within(form).getByRole('button', { name: 'Müşteriyi oluştur' }),
    );
  });

  it('shows each error at its field', async () => {
    const post = vi.fn();
    server.use(
      http.post('*/api/quotes', () => {
        post();
        return HttpResponse.json({}, { status: 201 });
      }),
      ...standard(),
    );
    const { user, dialog } = await openDialog();
    await user.type(within(dialog).getByLabelText('Tutar (₺, KDV hariç)'), '0');
    await user.click(within(dialog).getByRole('button', { name: 'Teklifi aç' }));

    for (const [label, message] of [
      ['Müşteri', 'Müşteri seçin.'],
      ['Teklif başlığı', 'Teklif başlığı girin (en çok 200 karakter).'],
      ['Tutar (₺, KDV hariç)', "Tutar girin; 0'dan büyük olmalı."],
    ] as const) {
      const field = within(dialog).getByLabelText(label);
      expect(field).toHaveAttribute('aria-invalid', 'true');
      expect(field).toHaveAccessibleDescription(message);
    }
    for (const [amount, message] of [
      ['-5', "Tutar girin; 0'dan büyük olmalı."],
      ['1000,5', 'Tutar tam lira olmalı ve 999.999.999.999 ₺’yi aşmamalı.'],
      ['1.000.000.000.000', 'Tutar tam lira olmalı ve 999.999.999.999 ₺’yi aşmamalı.'],
    ] as const) {
      const field = within(dialog).getByLabelText('Tutar (₺, KDV hariç)');
      await user.clear(field);
      await user.type(field, amount);
      await user.click(within(dialog).getByRole('button', { name: 'Teklifi aç' }));
      expect(field).toHaveAccessibleDescription(message);
    }
    expect(post).not.toHaveBeenCalled();
  });

  it('has no responsible field for sales', async () => {
    server.use(...standard());
    const { dialog } = await openDialog('Sales');
    expect(within(dialog).queryByLabelText('Sorumlu')).not.toBeInTheDocument();
  });

  it('lets the owner choose the responsible person', async () => {
    server.use(...standard());
    const { dialog } = await openDialog('Owner');
    const select = within(dialog).getByLabelText('Sorumlu');
    expect(
      within(select)
        .getAllByRole('option')
        .map((o) => o.textContent),
    ).toEqual(['Varsayılan: teklifi açan kişi', 'Ayşe Yılmaz', 'Aslı Demir']);
  });

  it('moves focus into the customer form and back, and Escape still works', async () => {
    server.use(
      http.get('*/api/customers', () => HttpResponse.json([])),
      ...standard(),
    );
    const { user, dialog } = await openDialog();
    await user.type(within(dialog).getByLabelText('Müşteri'), 'Doruk');
    await user.click(await within(dialog).findByRole('button', { name: /yeni müşteri oluştur/ }));

    const form = screen.getByRole('dialog', { name: 'Yeni müşteri' });
    expect(within(form).getByLabelText('Unvan')).toHaveFocus();
    for (let i = 0; i < 8; i++) {
      await user.tab();
      expect(form).toContainElement(document.activeElement as HTMLElement);
    }
    await user.keyboard('{Escape}');
    const back = screen.getByRole('dialog', { name: 'Yeni Teklif' });
    expect(back).toContainElement(document.activeElement as HTMLElement);
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('names the two cancel buttons apart', async () => {
    server.use(
      http.get('*/api/customers', () => HttpResponse.json([vega])),
      ...standard(),
    );
    const { user, dialog } = await openDialog();
    await user.type(within(dialog).getByLabelText('Müşteri'), 'vega');
    const suggestion = await within(dialog).findByRole('button', { name: /Vega Lojistik/ });
    expect(within(dialog).getByLabelText('Müşteri')).not.toHaveAttribute('role');
    expect(within(dialog).queryByRole('listbox')).not.toBeInTheDocument();
    expect(within(dialog).getByRole('status')).toHaveTextContent('1 müşteri bulundu');
    await user.click(suggestion);
    expect(within(dialog).getByRole('button', { name: 'Müşteriyi değiştir' })).toBeInTheDocument();
    expect(within(dialog).getAllByRole('button', { name: 'Vazgeç' })).toHaveLength(1);
  });

  it('keeps focus inside and closes with Escape', async () => {
    server.use(...standard());
    const { user, dialog } = await openDialog();
    for (let i = 0; i < 12; i++) {
      await user.tab();
      expect(dialog).toContainElement(document.activeElement as HTMLElement);
    }
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});
