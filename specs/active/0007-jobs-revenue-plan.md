# Spec 0007 — Jobs and revenue plan

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0007-plan.md`
- Self-critique: done — gaps folded in, approved with the spec by Ekin Ilgın Tektürk, 2026-12-27

## Intent
First half of "İşler ve Gelir" (split by the human, 2026-12-27). The owner turns a won quote
into a job and spreads its contract amount over the months as a revenue plan, so "which month
brings how much money, and what is late?" is answered from the quote chain instead of a
spreadsheet. A job can also be opened without a quote (a maintenance contract, a direct order).
Success: one flow from a won quote to a job, the plan's lines always add up to the contract amount
to the kuruş, and a line whose month has ended shows as late on its own. Deliberately not done
here: recording collections, partial collections, completing or cancelling a job, editing lines
(spec 0008, "Tahsilat"); the open-ended monthly template; targets and the scorecard; invoices and
VAT; expenses; EventLog.

## Requirements
- **R1 Job from a won quote** (human, 2026-12-27): only the Owner opens jobs (role matrix). A
  KAZANILDI quote without a job shows "İş aç" in its detail; when the Owner closes a quote as
  Kazanıldı, the closing dialog goes straight on to the job dialog after the result is saved.
  The contract amount is the latest revision's and cannot be changed (BR-7); the customer comes
  from the quote; the title comes from the quote and may be edited; the responsible person is the
  quote's. A quote has at most one job; a second attempt is refused and writes nothing. In the
  pipeline, a won quote with a job shows its job number as a link next to the state.
- **R2 Job without a quote:** the Owner picks a customer or creates one in place (as 0005), enters
  a title, the contract amount (whole lira, greater than 0, at most 999.999.999.999 — except with
  the monthly template, R4) and the responsible person (an Owner or Sales user).
- **R3 Number:** each organization numbers its jobs from 1 with a counter that never resets;
  stored `JOB-NNNN`, shown `İŞ-NNNN` (BR-2, BR-3). Jobs opened at the same moment never share or
  skip a number.
- **R4 Allocation template and start month:** the start month defaults to the current month in
  the organization's time zone and may be from 12 months back to 24 months ahead.
  - **Tek seferlik:** one line, in the start month, for the whole amount.
  - **Eşit taksit:** N monthly lines from the start month, N from 2 to 60; each line is the amount
    divided by N, rounded half away from zero to the kuruş; the remainder goes on the last line
    (BR-12).
  - **Aylık tekrarlı** (jobs without a quote only): a monthly amount (whole lira) and an end month;
    one line per month from the start to the end month, at most 60 months; the contract amount is
    the monthly amount times the number of months and must stay within the R2 limit. A job from a
    quote has a fixed amount, so "Eşit taksit" covers it.
- **R5 Revenue lines:** one line per month, each BEKLİYOR when created. The lines always add up
  exactly to the contract amount. A BEKLİYOR line whose month has ended, in the organization's
  time zone, shows as GECİKTİ with the days counted from the month's last day, in that time zone
  (BR-11); this is computed, never stored. Lines are not changed in this spec; since collections
  come in 0008, every line of an ended month shows as GECİKTİ here, which is the true state.
- **R6 Jobs list:** "İşler ve Gelir" in the menu opens the list (no longer "Yakında"). Header: the
  active jobs' total contract amount and count, this month's planned amount and the overdue
  amount. Columns: job (title, number, source quote number or "teklifsiz"), customer, contract
  amount, state, collected, remaining, responsible. Newest first, 50 per page; a "Sorumlu" filter
  for the Owner and Finance.
- **R7 Job detail:** the source quote line ("Kaynak teklif: TKF-… (R<n>, ₺…) → sözleşme ₺… ·
  customer · Sorumlu: …", the quote number a link to the pipeline) or "Teklifsiz iş"; the revenue
  plan table (Dönem, Planlanan, Durum, Tahsilat tarihi — always "—" here) with a totals row
  (collected, overdue, remaining); the job card (state AKTİF, contract amount "KDV hariç", start
  month, the template in words, this quarter's planned amount — planned, not collected) and this quarter's lines by month.
- **R8 Access** (human, 2026-12-27): the Owner sees every job and opens jobs; Finance sees every
  job, read only; Sales sees only the jobs it is responsible for, read only; the Viewer sees no
  job. A job the caller may not see is "not found"; an action the caller's role may not take is
  "forbidden". The organization comes only from the session.
- **R9 Formats:** money as 0005 (list "₺395 bin", "₺2,14 Mn"; detail and dialogs "₺395.000", and
  kuruş where a line has them: "₺33.333,34"); months as "Eylül 2026".

## User experience
- **Flow A:** pipeline → a won quote → "İş aç" (or the Owner's "Sonuçlandır → Kazanıldı", which
  continues to the same dialog) → title, start month, template, preview of the lines → "İşi aç" →
  the job detail opens and the quote row shows "İŞ-NNNN".
- **Flow B:** "İşler ve Gelir" → "Yeni İş" → customer, title, responsible, amount, start month,
  template, preview → "İşi aç" → the job detail.
- **States:** list (Owner, Finance, Sales); empty list; loading; error with "Yeniden dene"; no
  access (Viewer); job detail; job dialog with field errors and a live preview; "already opened"
  message; a won quote's detail with and without a job.
- **Messages:** already opened — "Bu teklif için zaten bir iş açılmış."; end before start — "Bitiş
  ayı başlangıç ayından önce olamaz."; empty list — "Henüz iş yok" / "Kazanılan bir teklifin
  detayından “İş aç” ile ya da teklifsiz “Yeni İş” ile ilk işinizi açtığınızda gelir planı burada
  görünecek."; no access — "Bu sayfaya erişiminiz yok" / "İşler ve Gelir, Görüntüleyici rolüne
  kapalı. Erişim gerekiyorsa kurum yöneticinize başvurun."
- **Design reference:** Claude artifact "Teklif Hattı mockup",
  https://claude.ai/artifact/5vBPfjpB6x2c9JgmSPbAsG — version `1798325116-76c0` (2026-12-27), page
  "0007": boards JobsList, JobsSales, JobDetail, QuoteWonNoJob, OpenJobFromQuote, OpenJobDirect,
  JobsEmpty, JobsNoAccess; loading and error follow the 0005 boards Loading and Error. The link
  opens the newest version; another version is a spec change (R-08).
- **Accessibility:** as 0005; the template is a radio group with a legend; the preview is a table
  with headers; the dialog keeps focus and closes with Escape; field errors and the "already
  opened" message are announced; desktop, at least 1024 px.

## Constraints & out of scope
- Sensitive area: Tenant isolation (human, 2026-12-27): new tables (jobs, revenue lines, the job
  counter), a reference from the job to the quote and the customer, and jobs opened at the same
  moment. Identity & access is not touched (B-28 stays deferred).
- Money in `numeric(18,2)` ↔ `decimal`; no floating point.
- A request waits at most 10 seconds before the error state.
- Out of scope: collections and partial collections (BR-10, BR-13), completing and cancelling a job
  (BR-8, BR-9), editing lines, the open-ended monthly template (BR-18), targets and the scorecard,
  invoices, VAT, EventLog, opening a job for a quote that is not KAZANILDI.

## Acceptance criteria
- [ ] AC-1 — The Owner opens a job from a KAZANILDI quote with "İş aç": the contract amount is the
  latest revision's, the customer and responsible person are the quote's, the title is editable;
  the quote row then shows the job number. A second attempt for the same quote, also two at the
  same moment, ends with one job; the other gets "Bu teklif için zaten bir iş açılmış." and writes
  nothing.
- [ ] AC-2 — When the Owner closes a quote as Kazanıldı, the job dialog opens after the result is
  saved; leaving it with "Vazgeç" keeps the quote KAZANILDI without a job and "İş aç" stays
  available.
- [ ] AC-3 — Opening a job for a quote in any other state (TASLAK, GÖNDERİLDİ, REVİZYONDA,
  KAYBEDİLDİ, VAZGEÇİLDİ) is refused; Sales, Finance and Viewer get "forbidden" for every opening;
  nothing is written.
- [ ] AC-4 — A job without a quote: customer picked or created in place; amount 0, a fraction and
  1.000.000.000.000 refused, 1 and 999.999.999.999 accepted; the responsible person must be an
  Owner or Sales user of the same organization; title 1–200 characters.
- [ ] AC-5 — Numbering: an organization's first job is `JOB-0001`, shown `İŞ-0001`; 20 jobs opened
  at the same moment get 20 different, consecutive numbers; two organizations count separately.
- [ ] AC-6 — Templates: one-off makes one line; ₺100.000 in 3 installments makes ₺33.333,33,
  ₺33.333,33, ₺33.333,34; N of 1 and 61 refused; monthly ₺25.000 from Ocak 2027 to Haziran 2027
  makes 6 lines and a ₺150.000 contract; an end before the start, more than 60 months and a total
  over the limit are refused; start months 12 back and 24 ahead accepted, 13 back and 25 ahead
  refused, in the organization's time zone. For every template the lines add up exactly to the
  contract amount.
- [ ] AC-7 — Overdue: a BEKLİYOR line for a month is BEKLİYOR until the month's last day 23:59 and
  GECİKTİ from the next day 00:00 in the organization's time zone, with the right day count;
  tested for Europe/Istanbul and America/New_York at the same instant.
- [ ] AC-8 — The list and the detail show what R6 and R7 describe, in the R9 formats: header
  totals, columns, newest first, 50 per page, the "Sorumlu" filter; the source quote line or
  "Teklifsiz iş"; the plan table with its totals row; the job card with the template in words and
  this quarter's planned amount, the quarter taken in the organization's time zone.
- [ ] AC-9 — Access: Sales sees only its own jobs, another's job is "not found" in the list and
  the detail; Finance sees all and cannot open a job; the Viewer gets the no-access page and
  "forbidden" from the service; no, expired or altered sign-in gets "unauthorized" and writes
  nothing.
- [ ] AC-10 — Tenant isolation: another organization's job, quote and customer ids give the same
  "not found" as unknown ids, on every job request; opening a job from another organization's won
  quote writes nothing in either organization; the new tables enforce row-level security for the
  application role, and a job can only refer to a quote and customer of its own organization.
- [ ] AC-11 — The screens match the 0007 boards: empty list, loading, error with "Yeniden dene",
  no access, the job dialog with field errors and a preview that follows the template, the "already
  opened" message; the dialog can be completed with the keyboard alone.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
