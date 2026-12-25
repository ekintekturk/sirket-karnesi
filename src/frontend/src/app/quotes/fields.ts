import { strings } from '../../shared/strings.tr';

const limits = { title: 200, name: 200, contact: 200, scopeNote: 2000, tags: 10, tag: 40 };
export const MAX_AMOUNT = 999_999_999_999;

/** "395.000", "395000", "-5" or "1000,5" → a number; text that is no number at all → null. */
export function parseAmount(text: string): number | null {
  const plain = text.trim().replace(/\./g, '').replace(',', '.');
  return /^-?\d+(\.\d+)?$/.test(plain) ? Number(plain) : null;
}

/** Client checks with the server's limits (spec 0005, AC-4); the server checks again. */
export function quoteErrors(input: {
  customerId: string | null;
  title: string;
  amount: string;
  scopeNote: string;
}): Record<string, string> {
  const errors = strings.quotes.form.errors;
  const result: Record<string, string> = {};
  if (!input.customerId) {
    result.customer = errors.customer;
  }
  if (!input.title.trim() || input.title.trim().length > limits.title) {
    result.title = errors.title;
  }
  const amount = parseAmount(input.amount);
  if (amount === null || amount <= 0) {
    result.amount = errors.amount;
  } else if (!Number.isInteger(amount) || amount > MAX_AMOUNT) {
    result.amount = errors.amountWhole;
  }
  if (input.scopeNote.length > limits.scopeNote) {
    result.scopeNote = errors.scopeNote;
  }
  return result;
}

export function splitTags(text: string): string[] {
  return [
    ...new Set(
      text
        .split(',')
        .map((t) => t.trim())
        .filter(Boolean),
    ),
  ];
}

export function customerErrors(input: {
  name: string;
  contact: string;
  tags: string;
}): Record<string, string> {
  const errors = strings.quotes.customer.errors;
  const result: Record<string, string> = {};
  if (!input.name.trim() || input.name.trim().length > limits.name) {
    result.name = errors.name;
  }
  if (input.contact.trim().length > limits.contact) {
    result.contact = errors.contact;
  }
  const tags = splitTags(input.tags);
  if (tags.length > limits.tags || tags.some((t) => t.length > limits.tag)) {
    result.tags = errors.tags;
  }
  return result;
}

/** Spec 0006, R1: the 0005 amount and note rules, and a revision must change something. */
export function revisionErrors(input: {
  amount: string;
  scopeNote: string;
  latestAmount: number;
  latestNote: string;
}): Record<string, string> {
  const errors = strings.quotes.form.errors;
  const result: Record<string, string> = {};
  const amount = parseAmount(input.amount);
  if (amount === null || amount <= 0) {
    result.amount = errors.amount;
  } else if (!Number.isInteger(amount) || amount > MAX_AMOUNT) {
    result.amount = errors.amountWhole;
  } else if (amount === input.latestAmount && input.scopeNote.trim() === input.latestNote.trim()) {
    result.amount = strings.quotes.revise.unchanged;
  }
  if (input.scopeNote.length > limits.scopeNote) {
    result.scopeNote = errors.scopeNote;
  }
  return result;
}
