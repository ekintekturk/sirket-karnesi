/** Spec 0007: answers of the jobs service, as the tests need them. */
export const jobRow = (over: Record<string, unknown> = {}) => ({
  id: 'j-1',
  number: 'İŞ-0001',
  title: 'Liman Otomasyon Projesi',
  quoteId: 'q-28',
  quoteNumber: 'TKF-2026-0028',
  customerId: 'c-1',
  customerName: 'Vega Liman İşletmesi',
  contractAmount: 1_100_000,
  state: 'Active',
  collected: 0,
  remaining: 1_100_000,
  responsibleUserId: 'u-asli',
  responsibleName: 'Aslı Demir',
  ...over,
});

export const jobPage = (rows: object[], over: Record<string, unknown> = {}) => ({
  rows,
  totalRows: rows.length,
  page: 1,
  pageSize: 50,
  activeTotal: 1_250_000,
  activeCount: rows.length,
  plannedThisMonth: 220_000,
  overdue: 660_000,
  ...over,
});

const line = (year: number, month: number, amount: number, daysLate = 0) => ({
  year,
  month,
  amount,
  overdue: daysLate > 0,
  daysLate,
});

export const jobDetail = {
  job: jobRow(),
  source: { quoteId: 'q-28', number: 'TKF-2026-0028', revision: 1, amount: 1_100_000 },
  startYear: 2026,
  startMonth: 9,
  template: 'EqualInstallments',
  installments: 5,
  monthlyAmount: null,
  endYear: null,
  endMonth: null,
  lines: [
    line(2026, 9, 220_000, 88),
    line(2026, 10, 220_000, 57),
    line(2026, 11, 220_000, 27),
    line(2026, 12, 220_000),
    line(2027, 1, 220_000),
  ],
  overdue: 660_000,
  quarterYear: 2026,
  quarter: 4,
  quarterPlanned: 660_000,
};

export const directDetail = {
  ...jobDetail,
  job: jobRow({
    id: 'j-2',
    number: 'İŞ-0002',
    quoteId: null,
    quoteNumber: null,
    contractAmount: 100_000,
    remaining: 100_000,
  }),
  source: null,
  startYear: 2027,
  startMonth: 1,
  template: 'MonthlyRecurring',
  installments: null,
  monthlyAmount: 25_000,
  endYear: 2027,
  endMonth: 6,
  lines: [line(2027, 1, 33_333.33), line(2027, 2, 33_333.33), line(2027, 3, 33_333.34)],
  overdue: 0,
  quarterYear: 2026,
  quarter: 4,
  quarterPlanned: 0,
};
