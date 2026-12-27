import { strings } from './strings.tr';

/**
 * Spec 0005, D2: Turkish lira. Short form in the list ("₺395 bin", "₺2,14 Mn"; never "B", which reads as
 * billion); full form in the detail ("₺395.000").
 */
const full = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 0 });
const two = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 2 });

export function fullAmount(amount: number): string {
  return `₺${full.format(amount)}`;
}

export function shortAmount(amount: number): string {
  if (amount >= 1_000_000) {
    return `₺${two.format(Math.floor(amount / 10_000) / 100)} Mn`;
  }
  if (amount >= 1_000) {
    return `₺${full.format(Math.floor(amount / 1_000))} bin`;
  }
  return fullAmount(amount);
}

const kurus = new Intl.NumberFormat('tr-TR', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

/** Spec 0007, R9: the full form, with kuruş where an amount has them ("₺33.333,34", "₺395.000"). */
export function exactAmount(amount: number): string {
  return Number.isInteger(amount) ? fullAmount(amount) : `₺${kurus.format(amount)}`;
}

/** "12.11.2026" (spec 0005, gap 7). */
export function shortDate(iso: string): string {
  const [year, month, day] = iso.split('-');
  return `${day}.${month}.${year}`;
}

/** "12 Ocak 2027" (spec 0008, R10): dates shown as text; the date field keeps the short form. */
export function longDate(iso: string): string {
  const [year, month, day] = iso.split('-');
  return `${Number(day)} ${strings.scorecard.months[Number(month) - 1]} ${Number(year)}`;
}
