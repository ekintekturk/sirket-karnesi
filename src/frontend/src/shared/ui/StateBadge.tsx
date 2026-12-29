/** The colours a state badge may take (app.css, `.badge-*`). */
export type BadgeTone =
  | 'active'
  | 'pending'
  | 'overdue'
  | 'collected'
  | 'completed'
  | 'cancelled'
  | 'sent'
  | 'revising'
  | 'won'
  | 'lost'
  | 'abandoned';

/** A state shown as a small badge; the text carries the meaning, the colour only repeats it. */
export function StateBadge({ tone, children }: { tone: BadgeTone; children: string }) {
  return <span className={`badge badge-${tone}`}>{children}</span>;
}
