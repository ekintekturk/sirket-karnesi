# Spec 0005 — Customers, opening a quote and the quote pipeline

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0005-plan.md`
- Self-critique: done — gaps folded in, approved with the spec by Ekin Ilgın Tektürk, 2026-12-25

## Intent
The salesperson wants the quotes they give out in one place instead of in e-mails and Excel files.
Each quote belongs to a customer and carries a number of its own (`TKF-YYYY-NNNN`); the pipeline
shows the open quotes, their amounts, states and age at a glance, so the owner sees what is on the
table. Success: the pilot organization's quotes are entered here (≥ 80 %, the brief's target) and
nobody asks "which version did we send?". This spec is the first of two (split, human,
2026-12-25): the customer card, opening a quote as R0 in TASLAK, and the pipeline screen.
Deliberately not done here: revisions, sending and closing (spec 0006); opening a job from a won
quote (the next feature, "İşler ve Gelir"); the public quote link; Excel import; PDF and e-mail.

## Requirements
- **R1** A quote is opened for a customer with a title, an amount, a scope note and a responsible
  person. A salesperson is always the responsible person of the quotes they open; the owner may
  choose any user with the Owner or Sales role. It starts in TASLAK with its first revision R0; R0 records the amount, the scope note and
  the day it was created, in the organization's time zone.
- **R2** Each quote gets a display number `TKF-YYYY-NNNN`: YYYY is the year of creation in the
  organization's time zone, NNNN counts per organization and per year from 0001, without gaps or
  repeats, also when many quotes are opened at the same moment. Another organization's numbers
  never affect it.
- **R3** A customer is a light card: name (required), contact (one free line: a person, e-mail or
  phone) and tags (free words, several). It is found or created from the "Yeni Teklif" form; there
  is no separate customer screen. Within one organization a name exists only once, compared
  without regard to letter case and surrounding or repeated spaces; the form offers the existing
  card instead. Owner and Sales create and edit cards; every salesperson sees every customer.
  Customers are not deleted. The search matches any part of the name, ignoring letter case with
  Turkish rules (İ/i, I/ı), and offers at most 10 cards.
- **R4** Amounts are whole Turkish lira, VAT excluded, greater than 0 and at most
  999.999.999.999. The pipeline shows them short — "₺395 bin", "₺2,14 Mn" — and the detail shows
  them in full, "₺395.000" (human, 2026-12-25: not "K" or "B", which reads as billion).
- **R5** The pipeline lists quotes with title, number and current revision, customer, amount,
  state and age. Age is the number of whole days since the quote was opened, in the
  organization's time zone ("0 g" on the first day). The newest quote is listed first. The header shows the total amount and the
  count of the open quotes the user can see. Filters: state (default "Açık"), period (this
  quarter, last quarter, this year, all — default all; by the day the quote was opened, in the
  organization's time zone) and responsible person. Selecting a quote shows its detail: revision
  history (dates as "12.11.2026"), customer card and the actions the user may take.
- **R6** Access (docs/domain.md, RBAC): Owner sees and manages all quotes and may hand a quote to
  another responsible person with the Owner or Sales role (never Finance or Viewer). Sales sees and manages only the quotes they are responsible for; for
  them every other quote does not exist. Finance reads all quotes and customers and changes
  nothing. Viewer has no access to quotes or customers. The header figures count only what the
  user can see.
- **R7** Everything belongs to the signed-in user's organization. A quote can only be attached to a
  customer of the same organization; another organization's quotes and customers do not exist for
  the user, whatever id the request carries.

## User experience
- **Flow:** menu "Teklif Hattı" → pipeline (filter "Açık") → "Yeni Teklif" → find a customer or
  create one in place → title, amount, responsible, scope note → "Teklifi aç" → the new quote is
  selected in the pipeline with its detail open.
- **States:** loading · empty ("Henüz teklif yok", with "Yeni Teklif") · list with detail panel ·
  form with field errors · duplicate customer name · error with "Yeniden dene" · no permission
  (Viewer: "Bu sayfaya erişiminiz yok", with "Karneye dön") · Finance read-only (no "Yeni Teklif",
  no actions).
- **Messages:** empty — "Henüz teklif yok" / "İlk teklifinizi açtığınızda müşterisi, tutarı ve
  durumu burada görünecek."; duplicate — "Bu unvanla bir müşteri zaten var. Var olanı seçin.";
  amount — "Tutar girin; 0'dan büyük olmalı."; error — the one of 0001 ("Servise ulaşılamıyor" /
  "Şu an sunucuya bağlanamıyoruz. Birkaç saniye sonra yeniden deneyin." / "Yeniden dene").
- **Design reference:** Claude artifact "Teklif Hattı mockup",
  https://claude.ai/artifact/5vBPfjpB6x2c9JgmSPbAsG — version `1798155799-20c7` (2026-12-25), page
  "0005": boards Main (Owner), Sales, Finance, Empty, NewQuote, NewCustomer, NoAccess, Loading,
  Error. In this spec the header shows only the open total and count; the quarter's won/lost
  figures and win rate, the KAZANILDI / KAYBEDİLDİ rows and the "Revizyon ekle", "Gönder" and
  "Sonuçlandır" actions on those boards belong to spec 0006. The link opens the newest version;
  another version is a spec change (R-08).
- **Accessibility:** a real table with column headers; the state is text in the badge, not colour
  alone; every form field has a label and its error is tied to it and announced; the dialog keeps
  focus and closes with Escape; loading is announced; everything works by keyboard. The screen is
  for desktop (at least 1024 px wide); on a phone only the scorecard is promised (brief).

## Constraints & out of scope
- Sensitive area: Tenant isolation (human, 2026-12-25). The isolation catalog test checks every
  new table's policy and forced row security by itself, but not three things this spec adds: a
  reference to another organization's row (a foreign key check does not apply row security), the
  per-organization number counter under concurrency, and the 404 on every new operation for
  another organization's id. Identity & access is not touched: the authorization pipeline does not
  change; the new role rules get their own criteria.
- Length limits: title and customer name 200 characters, contact 200, scope note 2,000; at most
  10 tags of at most 40 characters each.
- Volume: up to 2,000 quotes a year and 10 users per organization (docs/domain.md). Open quotes
  are one list; closed ones come 50 to a page.
- A request waits at most 10 seconds before the error state (as 0001).
- Split: proposed 0005 (this) and 0006 (revisions, sending, closing); accepted — human,
  2026-12-25.
- Out of scope: revisions, sending, closing and the won/lost figures (0006); job from a won quote
  ("İşler ve Gelir"); public quote link; Excel import (B-15); PDF; e-mail; deleting customers or
  quotes; a customer list screen; the phone layout of this screen.

## Acceptance criteria
- [ ] AC-1 — Owner and Sales open a quote for an existing customer: it appears in the pipeline in
  TASLAK as `TKF-<year>-<number>` · R0 with the entered amount, the creator as responsible person
  and today's date in the organization's time zone; its detail shows R0 with amount, scope note
  and date.
- [ ] AC-2 — Numbers count per organization and year: the first quote of 2026 is TKF-2026-0001;
  20 quotes opened at the same moment in one organization get 20 different, consecutive numbers;
  another organization's first quote is again 0001 (the concurrency case is an integration test:
  parallel openings in one organization, no repeat and no gap); at 00:00 on 1 January in the organization's
  time zone the next quote is TKF-<new year>-0001.
- [ ] AC-3 — In the form a customer is found by part of its name in any letter case, or created in
  place with name, contact and tags; a name that differs from an existing one only in letter case
  or spaces is refused with the duplicate message and the existing card is offered; the same name
  is accepted in another organization. Owner and Sales can edit a card; the edit shows on all its
  quotes.
- [ ] AC-4 — Invalid input saves nothing and shows the message at its field: no customer, empty
  title, empty, zero, negative, fractional or too large amount, a field over its length limit.
- [ ] AC-5 — The pipeline shows the columns of R5; amounts appear as "₺395 bin" and "₺2,14 Mn" in
  the list and in full in the detail; age is in whole days in the organization's time zone; the
  header shows the total and count of the open quotes the user can see; the state, period and
  responsible filters narrow the list and the header together.
- [ ] AC-6 — Sales sees only the quotes they are responsible for, in the list, the header and by
  direct address; another salesperson's quote returns "not found" exactly like a quote that does
  not exist; the responsible filter is not shown to them.
- [ ] AC-7 — Owner hands a quote to another salesperson: it moves to the new responsible person's
  pipeline and the previous one gets "not found" for it; a hand-over to a Finance or Viewer user
  is refused and changes nothing. A salesperson's "Yeni Teklif" form has no responsible field.
- [ ] AC-8 — Finance sees all quotes and customers but no "Yeni Teklif" or other action; a change
  sent by Finance anyway is refused as "not permitted" and changes nothing. Viewer sees "Bu sayfaya
  erişiminiz yok" with "Karneye dön", and the service refuses every quote and customer request.
- [ ] AC-9 — Another organization's quote or customer id, on every quote and customer operation
  (read, open, edit, hand over, search), returns "not found" exactly like an id that does not
  exist; a quote cannot be attached to another organization's customer even with its id; nothing
  of another organization appears in the list, the header or the search.
- [ ] AC-10 — With no quotes the empty state of the design is shown with "Yeni Teklif" (not for
  Finance); while loading the loading state is shown and announced; with the service unreachable,
  failing or slower than 10 seconds the error state is shown without technical details, and
  "Yeniden dene" recovers without reloading the page.
- [ ] AC-11 — Without a session, or with an expired or altered one, the pipeline address leads to
  sign-in and the service returns no quote or customer data.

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
