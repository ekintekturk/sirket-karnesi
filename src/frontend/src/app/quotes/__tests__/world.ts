import { http, HttpResponse } from 'msw';
import { noHistory } from '../../jobs/__tests__/world';

export const people = [
  { id: 'u-ayse', name: 'Ayşe Yılmaz', role: 'Owner' },
  { id: 'u-asli', name: 'Aslı Demir', role: 'Sales' },
];

export const row = (over: Record<string, unknown> = {}) => ({
  id: 'q-1',
  number: 'TKF-2026-0044',
  title: 'Depo Otomasyon Sistemi',
  currentRevision: 0,
  customerId: 'c-1',
  customerName: 'Vega Lojistik',
  amount: 395000,
  state: 'Draft',
  ageDays: 3,
  responsibleUserId: 'u-asli',
  responsibleName: 'Aslı Demir',
  ...over,
});

export const pageOf = (rows: object[], openTotal = 0, openCount = 0) => ({
  rows,
  openTotal,
  openCount,
  totalRows: rows.length,
  page: null,
  pageSize: 50,
});

export const detail = {
  quote: row(),
  customer: { id: 'c-1', name: 'Vega Lojistik', contact: 'Kerem Aydın', tags: ['lojistik'] },
  revisions: [
    { revisionNo: 0, amount: 395000, scopeNote: '60 gün teslim', createdOn: '2026-11-12' },
  ],
};

/** The service with one quote and the responsible list. */
export const standard = (rows: object[] = [row()], openTotal = 395000, openCount = 1) => [
  ...noHistory,
  http.get('*/api/quotes', () => HttpResponse.json(pageOf(rows, openTotal, openCount))),
  http.get('*/api/quotes/responsibles', () => HttpResponse.json(people)),
  http.get('*/api/quotes/:id', () => HttpResponse.json(detail)),
];
