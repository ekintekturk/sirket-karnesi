# Spec 0006 — Quote revisions, sending and closing

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Self-critique: done — gaps folded in, approved with the spec by Ekin Ilgın Tektürk, 2026-12-25

## Intent
Second half of the quote pipeline (split from 0005, human, 2026-12-25). When the price or the
scope changes, the salesperson adds a revision and the old ones stay exactly as they were, so
"which version did we send?" always has an answer. The salesperson marks a quote as sent, and
finally as won, lost with a reason, or abandoned; the header then shows the quarter's won and lost
quotes and the win rate, the figures the owner asks for at the month's end. Deliberately not done:
opening a job from a won quote (next feature, "İşler ve Gelir"), the public quote link, PDF and
e-mail.

## Requirements
- **R1** Revisions are never changed or deleted. A new revision (R1, R2, … numbered by the service)
  records a new amount and scope note and the day it was added, in the organization's time zone;
  it must change the amount or the scope note, or it is refused. The quote's amount is always its
  latest revision's. Amount and scope note follow the rules of 0005 (whole lira, greater than 0, at
  most 999.999.999.999; scope note at most 2,000 characters).
- **R2** States and moves (human, 2026-12-25):
  - TASLAK: "Revizyon ekle" keeps it in TASLAK; "Gönder" → GÖNDERİLDİ; "Sonuçlandır" → only
    VAZGEÇİLDİ.
  - GÖNDERİLDİ: "Revizyon ekle" → REVİZYONDA; "Sonuçlandır" → KAZANILDI, KAYBEDİLDİ or VAZGEÇİLDİ.
  - REVİZYONDA: "Revizyon ekle" stays REVİZYONDA; "Gönder" → GÖNDERİLDİ; "Sonuçlandır" → KAZANILDI,
    KAYBEDİLDİ or VAZGEÇİLDİ.
  - KAZANILDI, KAYBEDİLDİ, VAZGEÇİLDİ are final: no revision, no sending, no hand-over, no undo.
    The customer card stays editable.
  "Gönder" only marks the quote; no e-mail is sent and no link is made.
- **R3** Closing records the result and the closing day in the organization's time zone. KAYBEDİLDİ
  requires one reason — fiyat, rakip, zamanlama, diğer — and takes an optional note of at most 500
  characters; KAZANILDI and VAZGEÇİLDİ take an optional note and refuse a reason. Winning asks for
  no amount: the contract amount is the latest revision's. The detail shows each revision's day,
  and a closed quote's closing day and the user who closed it.
- **R4** Two actions on the same quote at the same moment (for example the owner closes it while
  the salesperson adds a revision): the first wins; the later one is refused as "the quote has
  changed" and changes nothing, and the page says "Teklif bu arada değişti; sayfayı yenileyin."
  No two revisions of one quote ever share a number.
- **R5** The header adds, for the current quarter in the organization's time zone by closing day:
  the number won and lost, the win rate by count — won / (won + lost) — and by amount — the won
  quotes' latest amounts over the won and lost quotes' latest amounts. VAZGEÇİLDİ counts in
  neither. With no won or lost quote the rates show "—". The figures follow the user's role (Sales:
  their own quotes) and the responsible filter, not the state or period filters. The 0005 state
  filter stays as it is: "Açık" hides closed quotes; they show under "Kazanıldı", "Kaybedildi",
  "Vazgeçildi" or "Tümü".
- **R6** Who may act follows 0005: Owner on every quote, Sales on the quotes they are responsible
  for (others' quotes do not exist for them), Finance and Viewer never. Finance sees the results
  and the figures.
- **R7** Everything belongs to the signed-in user's organization: another organization's quote id
  on any new operation is "not found", exactly like an id that does not exist.

## User experience
- **Flow:** pipeline → select a quote → in its detail "Revizyon ekle" (dialog: new amount, scope
  note) / "Gönder" / "Sonuçlandır" (dialog: Kazanıldı, Kaybedildi with a reason, Vazgeçildi; note)
  → the detail and the list show the new revision or state at once.
- **States:** detail with the actions the state and the role allow; revision dialog with field
  errors; closing dialog (a TASLAK quote offers only Vazgeçildi; the reason appears for
  Kaybedildi); a closed quote's detail shows the result, reason, note, closing day and who closed
  it, with no actions; "the quote has changed" message; the 0005 states (loading, error, empty,
  no access) unchanged.
- **Messages:** conflict — "Teklif bu arada değişti; sayfayı yenileyin."; closing warning —
  "Sonuç kesindir: geri alınamaz ve teklife yeni revizyon eklenemez."; revision note — "Revizyon
  eklenince teklif REVİZYONDA olur. Müşteriye ilettiğinizde “Gönder” ile yeniden GÖNDERİLDİ
  yapın." (only for a sent quote); unchanged revision — "Tutar ya da kapsam notu değişmeli."; reason
  missing — "Kayıp nedenini seçin."
- **Design reference:** Claude artifact "Teklif Hattı mockup",
  https://claude.ai/artifact/5vBPfjpB6x2c9JgmSPbAsG — version `1798199092-f7ab` (2026-12-25), page
  "0006": boards Revise, Close, DetailDraft, DetailClosed; and from page "0005" the header,
  the won/lost rows and the detail panel's actions on Main, Sales and Finance. The link opens the
  newest version; another version is a spec change (R-08).
- **From the 0005 VERIFY (human, 2026-12-25):** the detail shows the state badge and "Sorumlu:
  <name>" under the title (as the boards); the duplicate-name offer "Var olanı seç" moves to the
  customer dialog's footer (NewCustomer board); long titles in the table may wrap, nothing is cut.
- **Accessibility:** as 0005; the result and reason are radio groups with a legend; the dialogs
  keep focus and close with Escape; the conflict and field errors are announced.

## Constraints & out of scope
- Sensitive area: Tenant isolation (human, 2026-12-25): new columns and rows on the quote tables,
  revisions that stay insert-only for the application role, and actions racing on one quote.
  Identity & access is not touched (the authorization pipeline does not change; B-28 stays
  deferred, so Finance or Viewer sending an invalid body may still get 400 before 403; AC-8 tests
  valid bodies). The revisions table's insert-only grant comes from 0005; AC-2 proves it holds.
- Volume and limits as 0005; a request waits at most 10 seconds before the error state.
- Out of scope: job from a won quote ("İşler ve Gelir"); public quote link; PDF; e-mail; undoing a
  result; deleting a revision or a quote; reasons other than the four codes.

## Acceptance criteria
- [ ] AC-1 — Owner and Sales add a revision: it gets the next number, the given amount and scope
  note and today's date in the organization's time zone; the earlier revisions are unchanged; the
  list and the header show the new amount; a TASLAK quote stays TASLAK, a GÖNDERİLDİ one becomes
  REVİZYONDA, a REVİZYONDA one stays. A revision that changes neither amount nor scope note, or
  breaks the 0005 limits, is refused with the message at its field and saves nothing.
- [ ] AC-2 — The application's database account cannot change or delete a revision: an UPDATE or
  DELETE on the revisions table as that account fails (database test).
- [ ] AC-3 — "Gönder" moves TASLAK and REVİZYONDA to GÖNDERİLDİ; on GÖNDERİLDİ or a closed quote it
  is refused and changes nothing.
- [ ] AC-4 — "Sonuçlandır": from GÖNDERİLDİ or REVİZYONDA to KAZANILDI, KAYBEDİLDİ (reason
  required) or VAZGEÇİLDİ; from TASLAK only VAZGEÇİLDİ; the result, reason, note, closing day in
  the organization's time zone and the closing user are kept and shown. A missing reason for
  KAYBEDİLDİ, a reason for another result, an unknown reason or a note over 500 characters is
  refused and changes nothing.
- [ ] AC-5 — A closed quote takes no revision, no sending, no hand-over and no second result; each
  is refused and changes nothing; its detail shows no action; its customer card is still editable.
- [ ] AC-6 — Two actions on one quote at the same moment (revision and closing; two revisions):
  exactly one succeeds, the other is refused as "the quote has changed" and leaves nothing behind;
  no two revisions share a number (integration test with parallel requests); the page shows
  "Teklif bu arada değişti; sayfayı yenileyin."
- [ ] AC-7 — The header shows this quarter's won and lost counts and the win rate by count and by
  amount, by closing day in the organization's time zone (a quote closed at 23:30 on 31 March
  Istanbul time counts in Q1, one at 00:30 on 1 April in Q2); VAZGEÇİLDİ counts in neither; with
  none, "—"; the figures follow the role and the responsible filter, not the state or period
  filters.
- [ ] AC-8 — Sales acts only on their own quotes: another salesperson's quote is "not found" for
  every new action, exactly like a missing quote. Finance and Viewer are refused as "not permitted"
  for every new action and nothing changes; Finance sees results and figures but no action.
- [ ] AC-9 — Another organization's quote id on every new operation (revision, send, close)
  returns "not found" exactly like an id that does not exist, and the other organization's quote is
  unchanged; nothing of another organization enters the won/lost figures.
- [ ] AC-10 — The detail shows the state badge and "Sorumlu: <name>"; the actions shown match the
  state and the role; the revision and closing dialogs show field errors at their fields, keep
  focus and close with Escape; the closing dialog of a TASLAK quote offers only Vazgeçildi; the
  duplicate-name offer "Var olanı seç" is in the customer dialog's footer.
- [ ] AC-11 — Without a session, or with an expired or altered one, every new operation returns no
  data and changes nothing.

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
