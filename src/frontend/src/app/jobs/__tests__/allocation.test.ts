import { describe, expect, it } from 'vitest';
import { allocate, contractOf, monthsBetween, plus } from '../allocation';

const jan2027 = { year: 2027, month: 1 };
const sum = (lines: { amount: number }[] | null) =>
  Math.round((lines ?? []).reduce((total, l) => total + l.amount * 100, 0)) / 100;

describe('Allocation preview (spec 0007, AC-6)', () => {
  it('makes one line for a one-off job', () => {
    expect(allocate(250_000, jan2027, { kind: 'OneOff' })).toEqual([
      { month: jan2027, amount: 250_000 },
    ]);
  });

  it('splits ₺100.000 in 3 with the kuruş remainder on the last line', () => {
    const lines = allocate(100_000, jan2027, { kind: 'EqualInstallments', installments: 3 });
    expect(lines?.map((l) => l.amount)).toEqual([33_333.33, 33_333.33, 33_333.34]);
    expect(lines?.map((l) => l.month)).toEqual([jan2027, plus(jan2027, 1), plus(jan2027, 2)]);
  });

  it('rounds a midpoint half away from zero (₺1.001 / 8)', () => {
    const lines = allocate(1_001, jan2027, { kind: 'EqualInstallments', installments: 8 });
    expect(lines?.map((l) => l.amount)).toEqual([
      125.13, 125.13, 125.13, 125.13, 125.13, 125.13, 125.13, 125.09,
    ]);
  });

  it('refuses 1 and 61 installments and an amount too small to split', () => {
    expect(allocate(100_000, jan2027, { kind: 'EqualInstallments', installments: 1 })).toBeNull();
    expect(allocate(100_000, jan2027, { kind: 'EqualInstallments', installments: 61 })).toBeNull();
    expect(allocate(1, jan2027, { kind: 'EqualInstallments', installments: 60 })).toBeNull();
  });

  it('makes six lines and a ₺150.000 contract for monthly ₺25.000 from Ocak to Haziran 2027', () => {
    const template = {
      kind: 'MonthlyRecurring' as const,
      monthlyAmount: 25_000,
      end: { year: 2027, month: 6 },
    };
    const contract = contractOf(0, jan2027, template);
    expect(contract).toBe(150_000);
    expect(allocate(contract, jan2027, template)).toHaveLength(6);
  });

  it('refuses an end before the start and more than 60 months', () => {
    expect(
      allocate(0, jan2027, {
        kind: 'MonthlyRecurring',
        monthlyAmount: 25_000,
        end: { year: 2026, month: 12 },
      }),
    ).toBeNull();
    expect(
      allocate(0, jan2027, {
        kind: 'MonthlyRecurring',
        monthlyAmount: 25_000,
        end: plus(jan2027, 60),
      }),
    ).toBeNull();
    expect(monthsBetween(jan2027, plus(jan2027, 59))).toBe(60);
  });

  it('adds up exactly to the amount for every N from 2 to 60', () => {
    for (const amount of [100_000, 1_100_000, 999_999_999_999, 18, 7_777]) {
      for (let n = 2; n <= 60; n++) {
        const lines = allocate(amount, jan2027, { kind: 'EqualInstallments', installments: n });
        if (lines) {
          expect(sum(lines)).toBe(amount);
        }
      }
    }
  });

  it('crosses the year', () => {
    expect(plus({ year: 2026, month: 11 }, 3)).toEqual({ year: 2027, month: 2 });
    expect(plus({ year: 2026, month: 1 }, -12)).toEqual({ year: 2025, month: 1 });
  });
});
