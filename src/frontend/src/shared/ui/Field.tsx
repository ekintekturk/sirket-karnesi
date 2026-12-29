import type { ReactNode } from 'react';

interface InputProps {
  id: string;
  'aria-invalid': boolean;
  'aria-describedby'?: string;
}

/** A labelled field whose error is tied to it and announced (spec 0005, accessibility). */
export function Field({
  id,
  label,
  hint,
  error,
  children,
}: {
  id: string;
  label: string;
  hint?: string;
  error?: string;
  children: (props: InputProps) => ReactNode;
}) {
  const described =
    [hint && `${id}-ipucu`, error && `${id}-hata`].filter(Boolean).join(' ') || undefined;
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children({ id, 'aria-invalid': Boolean(error), 'aria-describedby': described })}
      {hint && (
        <span id={`${id}-ipucu`} className="field-hint">
          {hint}
        </span>
      )}
      {error && (
        <span id={`${id}-hata`} role="alert" className="field-error">
          {error}
        </span>
      )}
    </div>
  );
}
