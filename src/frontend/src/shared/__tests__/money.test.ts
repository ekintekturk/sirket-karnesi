import { describe, expect, it } from 'vitest';
import { fullAmount, longDate, shortAmount, shortDate } from '../money';

describe('money', () => {
  it('writes thousands as "bin" and millions as "Mn"', () => {
    expect(shortAmount(395_000)).toBe('₺395 bin');
    expect(shortAmount(2_140_000)).toBe('₺2,14 Mn');
    expect(shortAmount(1_000_000)).toBe('₺1 Mn');
    expect(shortAmount(999_999)).toBe('₺999 bin');
    expect(shortAmount(850)).toBe('₺850');
  });

  it('never uses "B" or "K"', () => {
    for (const amount of [1_500, 395_000, 2_140_000, 999_999_999_999]) {
      expect(shortAmount(amount)).not.toMatch(/[BK]$/);
    }
  });

  it('writes the full amount with dots', () => {
    expect(fullAmount(395_000)).toBe('₺395.000');
    expect(fullAmount(999_999_999_999)).toBe('₺999.999.999.999');
  });

  it('writes the day first', () => {
    expect(shortDate('2026-11-12')).toBe('12.11.2026');
  });

  it('writes a shown date with the month name (spec 0008, R10)', () => {
    expect(longDate('2027-01-12')).toBe('12 Ocak 2027');
    expect(longDate('2026-12-05')).toBe('5 Aralık 2026');
  });
});
