import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { JobDetail } from '../JobDetail';
import { jobDetail, jobRow, line, noHistory } from './world';

const server = setupServer(...noHistory);
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => server.resetHandlers());
afterAll(() => server.close());

const withCollected = {
  ...jobDetail,
  job: jobRow({ collected: 220_000, remaining: 880_000 }),
  lines: [
    line(2026, 9, 220_000, 0, { state: 'Collected', collectedOn: '2026-10-02', note: null }),
    ...jobDetail.lines.slice(1),
  ],
  pendingCount: 4,
  pendingAmount: 880_000,
};

const completed = { ...withCollected, job: jobRow({ ...withCollected.job, state: 'Completed' }) };

const cancelled = {
  ...withCollected,
  job: jobRow({ ...withCollected.job, state: 'Cancelled', remaining: 0 }),
  lines: [
    withCollected.lines[0],
    ...jobDetail.lines.slice(1).map((l) => ({ ...l, state: 'Cancelled', overdue: false })),
  ],
  pendingCount: 0,
  pendingAmount: 0,
};

/** The detail answers `before`, then `after` once an action succeeded; actions are recorded. */
function service(before: object, after: object, answer = () => HttpResponse.json({ version: 4 })) {
  const calls: string[] = [];
  let done = false;
  server.use(
    http.get('*/api/jobs/:id', () => HttpResponse.json(done ? after : before)),
    http.delete('*/api/jobs/:id/lines/:lineId/collection', ({ request, params }) => {
      calls.push(
        `undo ${String(params.lineId)} v${new URL(request.url).searchParams.get('version')}`,
      );
      const reply = answer();
      done = reply.status === 200;
      return reply;
    }),
    http.post('*/api/jobs/:id/:action', async ({ request, params }) => {
      calls.push(`${String(params.action)} ${JSON.stringify(await request.json())}`);
      const reply = answer();
      done = reply.status === 200;
      return reply;
    }),
  );
  return calls;
}

const show = async (role: string) => {
  render(<JobDetail id="j-1" role={role} />);
  return screen.findByRole('table', { name: 'Gelir planı' });
};

describe('Job actions by role (spec 0008, R4–R7, AC-5–AC-8, AC-10)', () => {
  it('gives the Owner every action', async () => {
    service(withCollected, withCollected);
    await show('Owner');

    expect(
      screen.getByRole('button', { name: 'Eylül 2026 ₺220.000 tahsilatını geri al' }),
    ).toBeVisible();
    expect(
      screen.getByRole('button', { name: 'Ekim 2026 ₺220.000 satırını tahsil et' }),
    ).toBeVisible();
    expect(screen.getByRole('button', { name: 'İşi tamamla' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'İşi iptal et' })).toBeVisible();
  });

  it('lets Finance collect only', async () => {
    service(withCollected, withCollected);
    await show('Finance');

    expect(
      screen.getByRole('button', { name: 'Ekim 2026 ₺220.000 satırını tahsil et' }),
    ).toBeVisible();
    expect(screen.queryByRole('button', { name: /geri al/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'İşi tamamla' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'İşi iptal et' })).not.toBeInTheDocument();
  });

  it('gives Sales no action', async () => {
    service(withCollected, withCollected);
    const plan = await show('Sales');

    expect(screen.queryAllByRole('button')).toEqual([]);
    expect(within(plan).getAllByRole('row')[1]).toHaveTextContent(
      'Eylül 2026₺220.000TAHSİL EDİLDİ2 Ekim 2026——',
    );
  });
});

describe('Undo, complete and cancel (spec 0008, R4–R6)', () => {
  it('undoes a collection after its confirmation', async () => {
    const calls = service(withCollected, jobDetail);
    const user = userEvent.setup();
    await show('Owner');
    // The region is there, empty, before any action: only its text changes (review 0008, L-2).
    const region = screen.getByRole('status');
    expect(region).toBeEmptyDOMElement();

    await user.click(
      screen.getByRole('button', { name: 'Eylül 2026 ₺220.000 tahsilatını geri al' }),
    );
    const dialog = screen.getByRole('dialog', { name: 'Tahsilatı geri al?' });
    expect(dialog).toHaveTextContent('Eylül 2026 · ₺220.000 · 2 Ekim 2026');
    expect(dialog).toHaveTextContent(
      'Tahsilat silinir; satır yeniden bekleyen olur (dönemi bittiyse GECİKTİ). Tarih ve not temizlenir. Bölünmüş satırlar birleştirilmez.',
    );
    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı geri al' }));

    expect(calls).toEqual(['undo l-2026-9 v3']);
    expect(await screen.findByText('Tahsilat geri alındı.')).toBeInTheDocument();
    expect(region).toHaveTextContent('Tahsilat geri alındı.');
    expect(region).toHaveFocus();
    expect(
      await screen.findByRole('button', { name: 'Eylül 2026 ₺220.000 satırını tahsil et' }),
    ).toBeVisible();
  });

  it('completes the job after its confirmation; pending lines stay collectable', async () => {
    const calls = service(withCollected, completed);
    const user = userEvent.setup();
    await show('Owner');

    await user.click(screen.getByRole('button', { name: 'İşi tamamla' }));
    const dialog = screen.getByRole('dialog', { name: 'İşi tamamla?' });
    expect(dialog).toHaveTextContent(
      'İş TAMAMLANDI olur. Bekleyen 4 satır (₺880.000) tahsil edilmeye devam eder ve gecikmede görünmeye devam eder. Tamamlanan iş yeniden AKTİF yapılamaz.',
    );
    await user.click(within(dialog).getByRole('button', { name: 'İşi tamamla' }));

    expect(calls).toEqual(['complete {"version":3}']);
    expect(
      await screen.findByText('İş tamamlandı. Bekleyen satırlar tahsil edilmeye devam eder.'),
    ).toBeInTheDocument();
    // The message comes at once; the refreshed job follows it.
    await waitFor(() =>
      expect(screen.getByRole('complementary', { name: 'İş bilgisi' })).toHaveTextContent(
        'TAMAMLANDI',
      ),
    );
    expect(screen.queryByRole('button', { name: 'İşi tamamla' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'İşi iptal et' })).toBeVisible();
    expect(
      screen.getByRole('button', { name: 'Ekim 2026 ₺220.000 satırını tahsil et' }),
    ).toBeVisible();
  });

  it('cancels the job after a confirmation that names what is cancelled', async () => {
    const calls = service(withCollected, cancelled);
    const user = userEvent.setup();
    await show('Owner');

    await user.click(screen.getByRole('button', { name: 'İşi iptal et' }));
    const dialog = screen.getByRole('dialog', { name: 'İşi iptal et?' });
    expect(dialog).toHaveTextContent(
      '4 bekleyen satır, ₺880.000 iptal edilir; gecikmeden, kalandan ve projeksiyondan çıkar. Tahsil edilen ₺220.000 değişmez. İptal geri alınamaz; iptal edilen işte tahsilat kaydedilemez.',
    );
    // "Vazgeç" comes first, so a slip of Enter does not cancel the job.
    const order = within(dialog)
      .getAllByRole('button')
      .map((b) => b.textContent);
    expect(order.indexOf('Vazgeç')).toBeLessThan(order.indexOf('İşi iptal et'));
    await user.click(within(dialog).getByRole('button', { name: 'İşi iptal et' }));

    expect(calls).toEqual(['cancel {"version":3}']);
    expect(await screen.findByText('İş iptal edildi.')).toBeInTheDocument();
  });

  it('says 0 lines when nothing is pending', async () => {
    service({ ...withCollected, pendingCount: 0, pendingAmount: 0 }, cancelled);
    const user = userEvent.setup();
    await show('Owner');

    await user.click(screen.getByRole('button', { name: 'İşi iptal et' }));

    expect(screen.getByRole('dialog', { name: 'İşi iptal et?' })).toHaveTextContent(
      /^.*0 satır, ₺0 iptal edilir\. Tahsil edilen ₺220\.000 değişmez\./,
    );
  });

  it('shows a cancelled job with its banner, İPTAL lines and no action', async () => {
    service(cancelled, cancelled);
    const plan = await show('Owner');

    expect(
      screen.getByText(
        'Bu iş iptal edildi. Bekleyen satırlar iptal edildi; tahsil edilenler değişmedi. Tahsilat kaydedilemez.',
      ),
    ).toBeVisible();
    expect(within(plan).getAllByRole('row')[2]).toHaveTextContent('Ekim 2026₺220.000İPTAL——');
    expect(screen.queryAllByRole('button')).toEqual([]);
  });

  it('reloads with the refusal text when the job changed meanwhile', async () => {
    service(withCollected, withCollected, () =>
      HttpResponse.json({ code: 'state_changed' }, { status: 409 }),
    );
    const user = userEvent.setup();
    await show('Owner');

    await user.click(screen.getByRole('button', { name: 'İşi tamamla' }));
    await user.click(
      within(screen.getByRole('dialog', { name: 'İşi tamamla?' })).getByRole('button', {
        name: 'İşi tamamla',
      }),
    );

    expect(await screen.findByText('İşin durumu değişti; sayfa yenilendi.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('reaches every action by keyboard', async () => {
    service(withCollected, withCollected);
    const user = userEvent.setup();
    await show('Owner');

    const reached: string[] = [];
    for (let i = 0; i < 12; i += 1) {
      await user.tab();
      const focused = document.activeElement;
      if (focused instanceof HTMLButtonElement) {
        reached.push(focused.getAttribute('aria-label') ?? focused.textContent ?? '');
      }
    }
    expect(reached).toEqual(
      expect.arrayContaining([
        'İşi tamamla',
        'İşi iptal et',
        'Eylül 2026 ₺220.000 tahsilatını geri al',
        'Ekim 2026 ₺220.000 satırını tahsil et',
      ]),
    );
    // Back to the start, then to "İşi tamamla" by Tab alone, and Enter opens its confirmation.
    (document.activeElement as HTMLElement | null)?.blur();
    for (let i = 0; i < 12 && document.activeElement?.textContent !== 'İşi tamamla'; i += 1) {
      await user.tab();
    }
    await user.keyboard('{Enter}');
    expect(screen.getByRole('dialog', { name: 'İşi tamamla?' })).toBeVisible();
  });
});

describe('History on the job (spec 0012, AC-1, AC-7)', () => {
  it('shows the history to the Owner and Finance, not to Sales', async () => {
    for (const [role, shown] of [
      ['Owner', true],
      ['Finance', true],
      ['Sales', false],
    ] as const) {
      service(withCollected, withCollected);
      const { unmount } = render(<JobDetail id="j-1" role={role} />);
      await screen.findByRole('table', { name: 'Gelir planı' });
      expect(screen.queryByRole('region', { name: 'Geçmiş' }) !== null).toBe(shown);
      unmount();
    }
  });

  it('reloads the history after an action, so its entry shows at the top', async () => {
    let asked = 0;
    service(withCollected, jobDetail);
    server.use(
      http.get('*/api/jobs/:id/history', () => {
        asked += 1;
        return HttpResponse.json({ since: '2026-12-29', entries: [], hasMore: false });
      }),
    );
    const user = userEvent.setup();
    await show('Owner');
    await waitFor(() => expect(asked).toBe(1));

    await user.click(
      screen.getByRole('button', { name: 'Eylül 2026 ₺220.000 tahsilatını geri al' }),
    );
    const dialog = screen.getByRole('dialog', { name: 'Tahsilatı geri al?' });
    await user.click(within(dialog).getByRole('button', { name: 'Tahsilatı geri al' }));

    await waitFor(() => expect(asked).toBe(2));
  });
});
