# Spec 0006 — Quote revisions, sending and closing

- Status: Draft
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Self-critique: pending (after 0005 ships)

## Intent
Second half of the quote pipeline (split from 0005, human, 2026-12-25). When the price or the
scope changes, a new revision is added and the old ones stay as they were; the salesperson marks a
quote as sent, and finally as won, lost with a reason, or abandoned. The header then shows the
quarter's won and lost quotes and the win rate. Deliberately not done: opening a job from a won
quote ("İşler ve Gelir"), the public quote link, PDF and e-mail.

## Requirements
- **R1** Revisions are never changed or deleted. Any change of amount or scope adds the next
  revision (R1, R2, …) with amount, scope note and the day in the organization's time zone; the
  quote's amount is always the latest revision's. A revision in TASLAK keeps the quote in TASLAK.
- **R2** "Gönder" only marks the quote as GÖNDERİLDİ; no e-mail is sent and no link is made. A
  revision added to a GÖNDERİLDİ quote moves it to REVİZYONDA; "Gönder" moves it back.
- **R3** From GÖNDERİLDİ or REVİZYONDA the quote is closed as KAZANILDI, KAYBEDİLDİ (a reason is
  required: fiyat, rakip, zamanlama, diğer; a short note is optional) or VAZGEÇİLDİ; from TASLAK
  only VAZGEÇİLDİ. Closing is final: no undo and no new revision.
- **R4** The header adds, for the current quarter in the organization's time zone by closing date,
  the number won and lost and the win rate by count and by amount; VAZGEÇİLDİ counts in neither.
  Figures count only the quotes the user can see.
- **R5** Who may act follows 0005: Owner on every quote, Sales on their own, Finance and Viewer
  never.

## User experience
- **Flow:** pipeline → select a quote → "Revizyon ekle" / "Gönder" / "Sonuçlandır" in the detail.
- **States:** revision form; closing dialog with reason; final states without actions.
- **Design reference:** Claude artifact "Teklif Hattı mockup",
  https://claude.ai/artifact/5vBPfjpB6x2c9JgmSPbAsG — version `1798155799-20c7` (2026-12-25), page
  "0006": boards Revise, Close; the header, rows and actions of the Main board.
- **Accessibility:** as 0005.

## Constraints & out of scope
- Sensitive area: Tenant isolation
- Out of scope: job from a won quote; public quote link; PDF; e-mail.

## Acceptance criteria
[NEEDS CLARIFICATION: criteria written and self-critiqued after 0005 ships]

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

## Notes from spec 0005

- VERIFY of 0005 (human, 2026-12-25): the detail panel lacks the design's state badge and "Sorumlu:" line, the
  duplicate offer "Var olanı seç" sits under the name field instead of the dialog footer, and long titles wrap
  in the Owner table at 1280 px. 0006 reworks the detail panel; settle these there.
- The design artifact's live version is `1798189402-8ee2` (it adds the 0006 page); 0005 stays pinned to
  `1798155799-20c7`. Pin the version 0006 is built against when its spec is approved.

