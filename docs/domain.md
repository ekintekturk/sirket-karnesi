# Domain

> The shared language between business, humans, and agents. If a term isn't here, expect the AI
> to invent its own meaning for it. **This file is self-sufficient:** the instructor brief
> (`sirket-karnesi-domain-brief-v2.pdf`, kept locally under `docs/brief/`, never committed) was its
> source at bootstrap (2026-12-20); nothing here may depend on reading it.

## Product & goal

**Şirket Karnesi (Company Scorecard)** — a multi-tenant SaaS for Turkish SMEs (5–100 people) that
joins the chain **quote → job → revenue plan → collection → target** into one management view.

- **Founding principle:** target achievement is never entered by hand; it flows from the chain.
  Any design that makes the user enter the same data twice is rejected (it turns the product into
  an Excel copy).
- **Not a CRM** (no contact history, activity tracking, marketing) and **not accounting software**
  (no invoices, VAT, official ledger). Position: the management scorecard between the two.
- **Personas:** Owner / GM (reads the scorecard, sets targets) · Sales (owns the quote pipeline) ·
  Finance / Operations (revenue plan, collections, expenses) · Viewer (read-only: partner,
  investor, advisor).
- **v1 scope:** six screens (Scorecard, Pipeline, Jobs & Revenue Plan, Public Quote Approval,
  Expenses, Targets); the whole chain; tokenized public quote approval link; Excel import
  (customers, open quotes, expenses) — mandatory; 4 roles + RBAC; Redis-cached scorecard;
  OpenTelemetry/Grafana; k6 month-end package; weekly scorecard e-mail digest.
- **v1 out of scope:** accounting integration, multi-currency, quote PDF generation,
  activity/task tracking, public API. (v2: Paraşüt/Logo integration, PDF template,
  notifications, SSO, API. v3: scenarios/projection, multi-currency, sector templates.)
- **v1 success criteria** (pilot company, 4 weeks live):
  1. ≥ 80 % of the pilot's quotes are in the system;
  2. monthly close takes ≤ 30 minutes;
  3. the GM opens the scorecard ≥ 2 times a week;
  4. "where are we against target?" is answered without Excel.
- **Performance target v1:** ≤ 10 users and ≤ 2,000 quotes/year per tenant; scorecard < 2 s.

## Ubiquitous language

Canonical term = English (code, docs, specs). Turkish = UI and conversation.

| Term | Turkish | Meaning | Notes / not to be confused with |
|---|---|---|---|
| Organization / Tenant | Kurum / Kiracı | A customer company of the SaaS; the isolation boundary. | Not `Customer`. |
| User | Kullanıcı | A person in one Organization with exactly one role: `Owner`, `Sales`, `Finance`, `Viewer`. | |
| Customer | Müşteri | Light card (name, contact, tags) that quotes and jobs attach to. | Deliberately no CRM depth. |
| Quote | Teklif | An offer to a Customer, with a revision chain. | |
| Revision | Revizyon | One version (R0, R1, …) of a Quote: amount, scope note, date. Append-only. | Not a separate Quote. |
| Pipeline | Teklif Hattı | Open quotes (`DRAFT`, `SENT`, `REVISING`). | |
| Win rate | Kazanma oranı | WON / (WON + LOST) over a period, by count and by amount. | ABANDONED excluded. |
| Job | İş (sözleşme) | A contract; normally converted from a WON Quote, may be opened directly. | |
| Allocation template | Dağıtım şablonu | How a Job's amount is spread over months: one-off, N equal installments, monthly recurring (with end or open-ended), manual. | |
| Revenue line | Gelir planı satırı | One month's planned amount of a Job. | |
| Collection | Tahsilat | Marking a Revenue line as received (date + optional note). | Not invoicing. |
| Overdue collection | Geciken tahsilat | A computed view: PENDING line whose period has ended. | Not a stored status. |
| Expense | Gider | Date, tenant-defined category, amount, description, optional recurrence. | |
| Target | Hedef | Monthly amount of the v1 metric (collected revenue). | |
| Actual | Gerçekleşme | Collected revenue in a period (cash basis). | |
| Scorecard | Karne | Computed view: target vs actual, open pipeline, income − expense, overdue collections, forward projection. | Not an entity; no table. |
| Public quote link | Public teklif bağlantısı | Unique, time-limited, tokenized URL where a Customer views and approves a Quote without logging in. | |
| Period | Dönem | A calendar month `YYYY-MM` in the tenant's time zone. | Value object, never a raw string. |
| EventLog | Olay kaydı | Append-only record of state transitions, revisions, target changes, approvals, security events. Spec 0012 records job opening, collection, undo, completion and cancellation, and quote sending, hand-over and closing — who, when and the values before and after — kept from `Organization.event_log_since` on; shown as "Geçmiş" on the job and quote details. | Revisions keep their own who/when (BR-5). |

## Business rules

**Identifiers**
- **BR-1:** Every entity has an internal technical id (UUID v7), never shown in the UI and
  carrying no meaning in URLs.
- **BR-2:** Display numbers are separate and unique per tenant (`UNIQUE (tenant_id, number)`):
  Quote `TKF-YYYY-NNNN` (counter resets yearly per tenant), Job `JOB-NNNN` stored, displayed as
  `İŞ-NNNN` (counter never resets). At least 4 digits; beyond 9999 the width grows — no overflow.
- **BR-3:** Display numbers are allocated from a per-tenant counter row under a row lock — never
  `MAX()+1`.

**Quote**
- **BR-4:** Quote states: `DRAFT → SENT ⇄ REVISING → WON | LOST | ABANDONED`. WON, LOST,
  ABANDONED are final.
- **BR-5:** Revisions R0, R1, … are append-only: never updated or deleted. The latest revision is
  the current one.
- **BR-6:** LOST requires a reason code: `price | competitor | timing | other`.

**Job**
- **BR-7:** A WON Quote opens a Job; its contract amount = the latest revision's amount. A Job
  may also be opened without a Quote (direct contract). A Quote has at most one Job; the Job holds
  the link (ADR 0004).
- **BR-8:** Job states: `ACTIVE → COMPLETED → CANCELLED`, and `ACTIVE → CANCELLED` (spec 0008).
  Only the Owner completes or cancels; neither is undone, and a job never returns to ACTIVE. A
  COMPLETED job's pending lines stay collectable and count as overdue as before.
- **BR-9:** Cancelling a Job cancels its PENDING Revenue lines (state CANCELLED: they leave the
  overdue figure, the remaining amount and the projection); COLLECTED lines remain unchanged. A
  CANCELLED job takes no collection and no undo.
- **Allocation templates as built (spec 0007):** one-off (one line, the whole amount in the start
  month); N equal installments, N from 2 to 60 (BR-12 below; an amount too small to give every
  line more than ₺0 is refused, which only touches amounts under ₺18); monthly recurring with an
  end month, at most 60 months, for Jobs without a Quote only (the contract amount is the monthly
  amount × months, within the ₺999.999.999.999 limit). The start month is from 12 months back to
  24 ahead of the current month in the tenant's time zone. The open-ended monthly template (BR-18)
  and manual lines come later.

**Revenue lines & collection**
- **BR-10:** Revenue line states: `PENDING ⇄ COLLECTED` (Owner and Finance collect; the Owner
  undoes a collection, which clears its date and note and never joins split lines again), and
  `PENDING → CANCELLED` through BR-9 only (spec 0008).
- **BR-11:** A line is **overdue** when it is PENDING and its period has ended: from the first day
  after the period's last day, in the tenant's time zone (a November line is overdue on 1 December).
  Overdue is computed, never stored.
- **BR-12:** The sum of a Job's Revenue lines equals its contract amount exactly; installment
  rounding (`MidpointRounding.AwayFromZero`, 2 decimals) puts the remainder on the last line.
- **BR-13:** Partial collection splits the line: the collected part becomes COLLECTED, the rest a
  new PENDING line in the same period. BR-12 still holds.
- **BR-14:** A collection is booked to the Period of its collection date in the tenant's time
  zone (`Organization.time_zone`, default `Europe/Istanbul`).

**Targets**
- **BR-15:** Targets are monthly; the v1 metric is collected revenue. Quarter and year targets are
  the sum of their months. A manual quarter target may be entered; its difference from the sum is
  shown as a warning.
- **BR-16:** Every target change is versioned (who, when, old value), so "lowering the target to
  hit it" is visible.

**Expenses & projection**
- **BR-17:** A recurring expense projects into future months until its end.
- **BR-18:** Forward projection = PENDING lines + recurring expenses. Fixed-term jobs project to
  contract end; open-ended monthly jobs project at most 12 months ahead.

**Public quote approval**
- **BR-19:** The approval request carries the revision number and amount the customer saw; if it
  is not the current latest revision, approval is refused (409) and the latest revision is shown.
- **BR-20:** Approval is single-use and idempotent (`UNIQUE (quote_id)`): a repeat returns the
  existing approval and opens no second Job. The approval record is immutable.
- **BR-21:** The link closes when the Quote is WON, LOST or ABANDONED, or when it expires
  (default 21 days).
- **BR-22:** The approval page states it is an order confirmation, not an e-signature.

**Money & accounting basis**
- **BR-23:** Amounts are VAT-excluded management figures in one currency per tenant; v1 works on
  cash basis (actual = collection). Reconciliation with official records is out of scope.
- **BR-24:** A user's e-mail is unique across all organizations, in any letter case: one person, one
  organization. A refusal never says which organization uses the address.

## Key domain invariants

- **Money:** C# `decimal` ↔ PostgreSQL `numeric(18,2)`. `float`/`double` are forbidden for money,
  everywhere (domain, DTOs, DB, frontend). The frontend never computes money; amounts cross the
  wire as culture-invariant strings (`"1234.50"`).
- **Append-only:** QuoteRevision, EventLog, target history and approval records are never updated
  or deleted. (KVKK retention, when decided, anonymizes personal fields — it does not delete rows.)
- **Isolation:** no data of one tenant is ever readable or writable by another (sensitive area 1).
- **Chain:** Target actuals are derived from collections only; no screen accepts a typed actual.
- **Scorecard:** monthly totals are queries/views — no aggregate table is stored.

## RBAC matrix (v1)

| Role | Quote | Job / Revenue | Expense | Target | Scorecard |
|---|---|---|---|---|---|
| Owner | all | all | all | write | all |
| Sales | own quotes | read | — | — | read |
| Finance | read | collections on jobs | all | — | read |
| Viewer | — | — | — | — | read |

A resource the user cannot see (another tenant, or outside their read scope) → **404**; visible
but the action is not permitted → **403**.

**[OPEN] Scorecard components by role:** the Scorecard shows targets (Finance has no Target
access) and expenses (Sales has no Expense access). Recommendation: filter components server-side
in the `GetScorecard` query; the cache key includes the role set. Decided in the Scorecard spec's
ANALYZE (sensitive area 2). Backlog B-1.

## Sensitive areas

A spec that touches one says so in Constraints (`Sensitive area: <name>`).

1. **Tenant isolation** — `tenant_id`, EF global filter, PostgreSQL RLS, tenant resolution.
2. **Identity & access** — login, passwords/JWT/refresh, RBAC pipeline, login rate limiting.
3. **Public quote link** — tokenized anonymous view/approve, immutable approval record, public
   rate limiting.
4. **Excel import** — untrusted file intake, formula injection (A03), imported rows written with
   the correct `tenant_id`.

Deliberately **not** sensitive: money calculations (guarded by the invariants above and tests),
EventLog/target history (invariants).

## Open decisions (from bootstrap, 2026-12-20)

See `specs/backlog.md` (Source: bootstrap 2026-12-20): scorecard role filtering (B-1), public
approval legal value (B-2), KVKK hosting region (B-3), KVKK retention of IP/user-agent (B-4),
accrual basis, month-close lock, extra target metrics, pricing, gross/VAT display (B-5…B-9).
