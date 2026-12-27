import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { AppShell } from '../AppShell';

function renderShell() {
  render(<AppShell onSignOut={() => undefined}>içerik</AppShell>);
  return within(screen.getByRole('navigation', { name: 'Ana menü' }));
}

describe('AppShell', () => {
  it('lists the six menu items in order and marks the rest as coming soon', () => {
    const items = renderShell().getAllByRole('listitem');
    expect(items.map((item) => item.textContent)).toEqual([
      'Karne',
      'Teklif Hattı',
      'İşler ve Gelir',
      'GiderlerYakında',
      'HedeflerYakında',
      'AyarlarYakında',
    ]);
  });

  it('marks only Karne as the current page', () => {
    const menu = renderShell();
    expect(menu.getAllByRole('link')).toHaveLength(3);
    expect(menu.getByRole('link', { name: 'Karne' })).toHaveAttribute('aria-current', 'page');
    expect(menu.getByRole('link', { name: 'Teklif Hattı' })).not.toHaveAttribute('aria-current');
  });

  it('marks Teklif Hattı as the current page at its address', () => {
    render(
      <AppShell onSignOut={() => undefined} page="quotes">
        içerik
      </AppShell>,
    );
    const menu = within(screen.getByRole('navigation', { name: 'Ana menü' }));
    expect(menu.getByRole('link', { name: 'Teklif Hattı' })).toHaveAttribute('href', '#/teklifler');
    expect(menu.getByRole('link', { name: 'Teklif Hattı' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    expect(menu.getByRole('link', { name: 'Karne' })).not.toHaveAttribute('aria-current');
  });

  it('marks İşler ve Gelir as the current page at its address (spec 0007)', () => {
    render(
      <AppShell onSignOut={() => undefined} page="jobs">
        içerik
      </AppShell>,
    );
    const menu = within(screen.getByRole('navigation', { name: 'Ana menü' }));
    expect(menu.getByRole('link', { name: 'İşler ve Gelir' })).toHaveAttribute('href', '#/isler');
    expect(menu.getByRole('link', { name: 'İşler ve Gelir' })).toHaveAttribute(
      'aria-current',
      'page',
    );
    expect(menu.getByRole('link', { name: 'Teklif Hattı' })).not.toHaveAttribute('aria-current');
  });

  it('gives neither mouse nor keyboard a way into an upcoming item', async () => {
    const user = userEvent.setup();
    const buttons = renderShell().getAllByRole('button');
    expect(buttons).toHaveLength(3);
    for (const button of buttons) {
      expect(button).toBeDisabled();
    }
    const reached: (Element | null)[] = [];
    for (let i = 0; i < 8; i++) {
      await user.tab();
      reached.push(document.activeElement);
    }
    expect(reached.some((element) => buttons.includes(element as HTMLElement))).toBe(false);
  });

  it('opens and closes the menu by keyboard and returns focus on Escape', async () => {
    const user = userEvent.setup();
    renderShell();
    const menu = document.getElementById('ana-menu');
    const toggle = screen.getByRole('button', { name: 'Menüyü aç' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(menu).toHaveAttribute('data-open', 'false');

    await user.tab();
    expect(toggle).toHaveFocus();
    await user.keyboard('{Enter}');
    expect(screen.getByRole('button', { name: 'Menüyü kapat' })).toHaveAttribute(
      'aria-expanded',
      'true',
    );
    expect(menu).toHaveAttribute('data-open', 'true');

    await user.tab();
    await user.keyboard('{Escape}');
    expect(menu).toHaveAttribute('data-open', 'false');
    expect(toggle).toHaveFocus();

    await user.keyboard(' ');
    expect(menu).toHaveAttribute('data-open', 'true');
    await user.keyboard(' ');
    expect(menu).toHaveAttribute('data-open', 'false');
  });

  it('shows the signed-in identity once it is known', () => {
    render(
      <AppShell
        onSignOut={() => undefined}
        identity={{
          organizationName: 'Örnek Mühendislik A.Ş.',
          userName: 'Ayşe Yılmaz',
          role: 'Viewer',
        }}
      >
        içerik
      </AppShell>,
    );
    const header = screen.getByRole('banner');
    expect(within(header).getByText('Ayşe Yılmaz')).toBeInTheDocument();
    expect(within(header).getByText('Görüntüleyici')).toBeInTheDocument();
    expect(within(header).getByText('AY')).toHaveAttribute('aria-hidden', 'true');
    expect(within(header).getByRole('button', { name: 'Çıkış yap' })).toBeInTheDocument();
    expect(document.querySelector('.sidebar-foot')).toHaveTextContent('Örnek Mühendislik A.Ş.');
  });

  it('shows no identity before it is known', () => {
    renderShell();
    expect(within(screen.getByRole('banner')).queryByText('Sahip')).not.toBeInTheDocument();
  });
});
