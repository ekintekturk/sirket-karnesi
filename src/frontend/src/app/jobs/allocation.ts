/** Spec 0007, R4: the preview mirrors the service's allocation (Domain/Jobs/AllocationTemplate). */
export interface Month {
  year: number;
  month: number;
}

export type Template =
  | { kind: 'OneOff' }
  | { kind: 'EqualInstallments'; installments: number }
  | { kind: 'MonthlyRecurring'; monthlyAmount: number; end: Month };

export interface PlannedLine {
  month: Month;
  amount: number;
}

export const MAX_INSTALLMENTS = 60;
export const MAX_MONTHS = 60;

const index = (m: Month) => m.year * 12 + (m.month - 1);

export function plus(m: Month, months: number): Month {
  const i = index(m) + months;
  return { year: Math.floor(i / 12), month: (i % 12) + 1 };
}

/** Months from start to end, both included; zero or less when the end is before the start. */
export const monthsBetween = (start: Month, end: Month) => index(end) - index(start) + 1;

export const sameMonth = (a: Month, b: Month) => index(a) === index(b);

/**
 * The lines of a template, or null when it cannot make them. Amounts are split in kuruş, so there is
 * no floating-point error: each share is rounded half away from zero to the kuruş and the remainder
 * goes on the last line (BR-12). The lines always add up to the contract amount.
 */
export function allocate(amount: number, start: Month, template: Template): PlannedLine[] | null {
  switch (template.kind) {
    case 'OneOff':
      return amount > 0 ? [{ month: start, amount }] : null;
    case 'EqualInstallments': {
      const n = template.installments;
      if (!Number.isInteger(n) || n < 2 || n > MAX_INSTALLMENTS || amount <= 0) {
        return null;
      }
      const total = Math.round(amount * 100);
      const share = Math.round(total / n);
      const last = total - share * (n - 1);
      if (share <= 0 || last <= 0) {
        return null;
      }
      return Array.from({ length: n }, (_, i) => ({
        month: plus(start, i),
        amount: (i === n - 1 ? last : share) / 100,
      }));
    }
    case 'MonthlyRecurring': {
      const n = monthsBetween(start, template.end);
      if (template.monthlyAmount <= 0 || n < 1 || n > MAX_MONTHS) {
        return null;
      }
      return Array.from({ length: n }, (_, i) => ({
        month: plus(start, i),
        amount: template.monthlyAmount,
      }));
    }
  }
}

/** The contract amount: the amount given, or monthly amount × months for the monthly template. */
export const contractOf = (amount: number, start: Month, template: Template) =>
  template.kind === 'MonthlyRecurring'
    ? template.monthlyAmount * Math.max(0, monthsBetween(start, template.end))
    : amount;
