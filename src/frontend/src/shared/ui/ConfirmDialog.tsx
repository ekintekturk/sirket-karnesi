import type { ReactNode } from 'react';
import { strings } from '../strings.tr';
import { Dialog } from './Dialog';

/**
 * A yes/no question in a dialog (spec 0008, UX: undo, complete, cancel). "Vazgeç" comes first so a
 * slip of Enter does not confirm; the error, when there is one, is announced.
 */
export function ConfirmDialog({
  title,
  subtitle,
  confirmLabel,
  tone = 'primary',
  busy = false,
  error,
  onConfirm,
  onClose,
  children,
}: {
  title: string;
  subtitle?: string;
  confirmLabel: string;
  tone?: 'primary' | 'danger';
  busy?: boolean;
  error?: string;
  onConfirm: () => void;
  onClose: () => void;
  children: ReactNode;
}) {
  return (
    <Dialog title={title} onClose={onClose}>
      {subtitle && <p className="dialog-subtitle">{subtitle}</p>}
      <div className="confirm-text">{children}</div>
      {error && (
        <p role="alert" className="notice notice-error">
          {error}
        </p>
      )}
      <div className="form-actions">
        <button type="button" className="secondary" onClick={onClose}>
          {strings.ui.cancel}
        </button>
        <button
          type="button"
          className={tone === 'danger' ? 'primary danger' : 'primary'}
          disabled={busy}
          onClick={onConfirm}
        >
          {busy ? strings.ui.working : confirmLabel}
        </button>
      </div>
    </Dialog>
  );
}
