import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ConfirmDialog } from '../ui/ConfirmDialog';
import { NotFound } from '../ui/NotFound';
import { StateBadge } from '../ui/StateBadge';

describe('shared ui (spec 0008, plan note)', () => {
  it('asks, confirms and closes with Escape', async () => {
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    render(
      <ConfirmDialog
        title="İşi iptal et?"
        confirmLabel="İşi iptal et"
        tone="danger"
        onConfirm={onConfirm}
        onClose={onClose}
      >
        <p>4 bekleyen satır iptal edilir.</p>
      </ConfirmDialog>,
    );
    const dialog = screen.getByRole('dialog', { name: 'İşi iptal et?' });
    expect(dialog).toHaveTextContent('4 bekleyen satır iptal edilir.');
    expect(screen.getByRole('button', { name: 'Vazgeç' })).toHaveFocus();
    await userEvent.click(screen.getByRole('button', { name: 'İşi iptal et' }));
    expect(onConfirm).toHaveBeenCalledOnce();
    await userEvent.keyboard('{Escape}');
    expect(onClose).toHaveBeenCalledOnce();
  });

  it('announces an error and blocks a second confirm while busy', () => {
    render(
      <ConfirmDialog
        title="T"
        confirmLabel="Evet"
        busy
        error="Olmadı."
        onConfirm={vi.fn()}
        onClose={vi.fn()}
      >
        <p>Metin</p>
      </ConfirmDialog>,
    );
    expect(screen.getByRole('alert')).toHaveTextContent('Olmadı.');
    expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
  });

  it('shows a badge and a not-found page with the way back', () => {
    render(
      <>
        <StateBadge tone="collected">TAHSİL EDİLDİ</StateBadge>
        <NotFound title="İş bulunamadı" text="Yok." backHref="#/isler" backLabel="Geri" />
      </>,
    );
    expect(screen.getByText('TAHSİL EDİLDİ')).toHaveClass('badge', 'badge-collected');
    expect(screen.getByRole('heading', { name: 'İş bulunamadı' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Geri' })).toHaveAttribute('href', '#/isler');
  });
});
