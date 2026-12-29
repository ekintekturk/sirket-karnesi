import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { countsInto, isoDay, plainAmount } from '../CollectDialog';
import { JobDetail } from '../JobDetail';
import { jobDetail, line, noHistory } from './world';

const server = setupServer(...noHistory);
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const collected = {
  ...jobDetail,
  version: 4,
  lines: [
    line(2026, 9, 100_000, 0, { state: 'Collected', collectedOn: '2026-12-20', note: 'EFT' }),
    line(2026, 9, 120_000, 88, { id: 'l-rest' }),
    ...jobDetail.lines.slice(1),
  ],
};

/** The job service: the detail (before, then after a save), the preview and the save itself. */
function service(save: () => Response = () => HttpResponse.json({ version: 4 })) {
  const sent: unknown[] = [];
  const previews: string[] = [];
  let saved = false;
  server.use(
    http.get('*/api/jobs/:id', () => HttpResponse.json(saved ? collected : jobDetail)),
    http.get('*/api/jobs/:id/lines/:lineId/collection/preview', ({ request }) => {
      const query = new URL(request.url).searchParams;
      previews.push(`${query.get('amount')}@${query.get('date')}`);
      const amount = query.get('amount');
      return amount === '220000'
        ? HttpResponse.json({ collected: 220_000, rest: 0, countsInYear: 2026, countsInMonth: 12 })
        : HttpResponse.json({
            collected: 100_000,
            rest: 120_000,
            countsInYear: 2026,
            countsInMonth: 12,
          });
    }),
    http.post('*/api/jobs/:id/lines/:lineId/collection', async ({ request }) => {
      sent.push(await request.json());
      const answer = save();
      saved = answer.status === 200;
      return answer;
    }),
  );
  return { sent, previews };
}

async function openFor(role = 'Owner') {
  const user = userEvent.setup();
  render(<JobDetail id="j-1" role={role} />);
  await user.click(
    await screen.findByRole('button', { name: 'Eylül 2026 ₺220.000 satırını tahsil et' }),
  );
  return { user, dialog: screen.getByRole('dialog', { name: 'Tahsilat kaydet' }) };
}

describe('Collect dialog (spec 0008, R1–R3, AC-2, AC-10)', () => {
  it('offers today and the whole line, and saves a full collection', async () => {
    const { sent } = service();
    const { user, dialog } = await openFor();

    expect(dialog).toHaveTextContent('Eylül 2026 satırı · planlanan ₺220.000 · GECİKTİ');
    expect(within(dialog).getByLabelText('Tahsilat tarihi')).toHaveValue('27.12.2026');
    expect(within(dialog).getByLabelText('Tutar (₺)')).toHaveValue('220.000');
    // The preview region is there before its text arrives, so it is announced (review 0008, L-2).
    const preview = within(dialog).getByRole('status');
    await waitFor(() =>
      expect(preview).toHaveTextContent(
        "₺220.000 TAHSİL EDİLDİ olur. Tahsilat Aralık 2026'ya sayılır.",
      ),
    );

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(sent).toEqual([{ date: '2026-12-27', amount: '220000', note: null, version: 3 }]);
    expect(await screen.findByText('Tahsilat kaydedildi.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('previews a partial collection from the service and names the rest after saving', async () => {
    const { sent, previews } = service();
    const { user, dialog } = await openFor();

    const amount = within(dialog).getByLabelText('Tutar (₺)');
    await user.clear(amount);
    await user.type(amount, '100.000');
    await user.type(within(dialog).getByLabelText('Not (isteğe bağlı)'), ' EFT ');

    expect(
      await within(dialog).findByText(
        "₺100.000 TAHSİL EDİLDİ olur, kalan ₺120.000 Eylül 2026 döneminde BEKLİYOR satır olarak kalır. Tahsilat Aralık 2026'ya sayılır.",
      ),
    ).toBeInTheDocument();
    // Debounced: the preview is asked for what was typed last, not for every key.
    expect(previews.at(-1)).toBe('100000@2026-12-27');
    expect(previews.filter((p) => p.startsWith('1000@'))).toEqual([]);

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(sent).toEqual([{ date: '2026-12-27', amount: '100000', note: 'EFT', version: 3 }]);
    expect(
      await screen.findByText(
        'Tahsilat kaydedildi: Eylül 2026, ₺100.000 (27 Aralık 2026). Kalan ₺120.000 aynı dönemde bekliyor.',
      ),
    ).toBeInTheDocument();
    // The message comes at once; the refreshed plan follows it (the old one stays meanwhile).
    await screen.findByRole('button', { name: 'Eylül 2026 ₺100.000 tahsilatını geri al' });
    const plan = screen.getByRole('table', { name: 'Gelir planı' });
    const rows = within(plan).getAllByRole('row');
    expect(rows[1]).toHaveTextContent('Eylül 2026₺100.000TAHSİL EDİLDİ20 Aralık 2026EFTGeri al');
    expect(rows[2]).toHaveTextContent('Eylül 2026₺120.000GECİKTİ · 88 gün——Tahsil et');
  });

  it.each([
    ['28.12.2026', '220.000', 'Tahsilat tarihi bugünden sonra olamaz.'],
    ['30.11.2025', '220.000', 'Tahsilat tarihi en erken 01.12.2025 olabilir.'],
    ['31.02.2026', '220.000', 'Tarihi GG.AA.YYYY biçiminde yazın.'],
    ['27.12.2026', '0', 'Tutar 0’dan büyük olmalı.'],
    ['27.12.2026', '100,005', 'Tutar en fazla 2 ondalık basamak olabilir.'],
  ])('refuses %s / %s before asking the service', async (date, amount, error) => {
    const { sent } = service();
    const { user, dialog } = await openFor();

    const dateField = within(dialog).getByLabelText('Tahsilat tarihi');
    await user.clear(dateField);
    await user.type(dateField, date);
    const amountField = within(dialog).getByLabelText('Tutar (₺)');
    await user.clear(amountField);
    await user.type(amountField, amount);
    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(within(dialog).getByRole('alert')).toHaveTextContent(error);
    expect(sent).toEqual([]);
  });

  it('shows the service’s reasons in the screen’s words', async () => {
    service(() =>
      HttpResponse.json(
        { detail: 'amount: at most the line amount; note: too long' },
        { status: 400 },
      ),
    );
    const { user, dialog } = await openFor();

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(
      await within(dialog).findByText('Tutar satır tutarını (₺220.000) aşamaz.'),
    ).toBeVisible();
    expect(within(dialog).getByText('Not en fazla 500 karakter olabilir.')).toBeVisible();
  });

  it.each([
    ['line_collected', 'Bu satır zaten tahsil edilmiş; plan güncellendi.'],
    ['job_cancelled', 'Bu iş iptal edilmiş; tahsilat kaydedilemez.'],
    ['state_changed', 'İşin durumu değişti; sayfa yenilendi.'],
  ])('closes and reloads the plan on the refusal %s', async (code, words) => {
    let reads = 0;
    service(() => HttpResponse.json({ code }, { status: 409 }));
    server.use(
      http.get('*/api/jobs/:id', () => {
        reads += 1;
        return HttpResponse.json(jobDetail);
      }),
    );
    const { user, dialog } = await openFor();

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(await screen.findByText(words)).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await waitFor(() => expect(reads).toBe(2));
  });

  it('keeps the dialog open with the connection text when the save fails', async () => {
    service(() => HttpResponse.error());
    const { user, dialog } = await openFor('Finance');

    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı kaydet' }));

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      'İşlem kaydedilemedi. Bağlantınızı kontrol edip yeniden deneyin.',
    );
  });

  it('closes with Escape (keyboard)', async () => {
    service();
    const { user } = await openFor();

    await user.keyboard('{Escape}');

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });
});

describe('Collect dialog helpers', () => {
  it('reads a Turkish date and amount as the service expects them', () => {
    expect(isoDay('03.01.2027')).toBe('2027-01-03');
    expect(isoDay('29.02.2027')).toBeNull();
    expect(isoDay('2027-01-03')).toBeNull();
    expect(plainAmount('33.333,33')).toBe('33333.33');
    expect(plainAmount('1.100.000')).toBe('1100000');
    expect(plainAmount('-5')).toBeNull();
    expect(plainAmount('abc')).toBeNull();
    expect(plainAmount('100.5')).toBeNull();
    expect(plainAmount('1.00.000')).toBeNull();
    expect(plainAmount('0.500')).toBeNull();
    expect(plainAmount('0,50')).toBe('0.50');
    expect(plainAmount('100,5')).toBe('100.5');
    expect(plainAmount('220000')).toBe('220000');
  });

  it.each([
    [2026, "Aralık 2026'ya"],
    [2027, "Aralık 2027'ye"],
    [2028, "Aralık 2028'e"],
    [2029, "Aralık 2029'a"],
    [2030, "Aralık 2030'a"],
    [2050, "Aralık 2050'ye"],
    [2000, "Aralık 2000'e"],
  ])('says the month a collection counts into with the right suffix (%i)', (year, words) => {
    expect(countsInto(year, 12)).toBe(words);
  });
});
