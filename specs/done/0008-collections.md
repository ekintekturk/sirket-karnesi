# Spec 0008 — Collections

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Self-critique: done — G1–G7 folded in, approved by Ekin Ilgın Tektürk, 2026-12-27

## Intent
Second half of "İşler ve Gelir" (split by the human, 2026-12-27). Finance or the owner marks a
job's revenue lines as collected when the money arrives, in full or in part; a collection counts
in the month of its date. The owner completes a finished job or cancels an abandoned one:
cancelling takes the pending lines out of the projection, collected lines stay. Success: "how much
money came in this month, and how much is late?" is answered without Excel, and a job's lines
always add up to its contract amount to the kuruş. Deliberately not done here: editing lines
(spec 0009), invoices and VAT, targets and the scorecard, EventLog.

## Requirements
- **R1 Collecting a line** (human, 2026-12-27): the Owner and Finance collect a BEKLİYOR or
  GECİKTİ line of an AKTİF or TAMAMLANDI job from the job detail's plan table. The dialog asks for
  the collection date, the amount and an optional note (at most 500 characters, plain text; a note of only spaces counts as none — G5). The date defaults
  to today and the amount to the line's amount.
- **R2 Collection date** (human, 2026-12-27): from the first day of the month 12 months before the
  current month up to today, both in the organization's time zone; a future date is refused. The
  date may lie before the job's start month or in another month than the line's (an advance
  payment, self-critique G2); the collection counts in the month of its date
  (BR-14), the line keeps its own month.
- **R3 Partial collection** (human, 2026-12-27): the amount is greater than ₺0 and at most the
  line's amount, kuruş allowed. Equal to the line's amount → the line becomes TAHSİL EDİLDİ. Less →
  the line becomes TAHSİL EDİLDİ for the collected amount and a new BEKLİYOR line for the rest is
  added in the same month (BR-13); it shows GECİKTİ if that month has ended (BR-11). The job's
  lines still add up exactly to its contract amount (BR-12).
- **R4 Undoing a collection** (human, 2026-12-27): the Owner may undo a collection on an AKTİF or
  TAMAMLANDI job (not İPTAL — G7); the line becomes BEKLİYOR again (or GECİKTİ by its month) with its collection date
  and note cleared. Lines split by a partial collection are not merged back. This extends BR-10
  (`PENDING ⇄ COLLECTED`); `docs/domain.md` is updated with this spec. Who undid what waits for the
  EventLog (backlog).
- **R5 Completing a job** (human, 2026-12-27): the Owner completes an AKTİF job at any time; it
  becomes TAMAMLANDI. Its pending lines stay collectable, keep counting as overdue when late and
  stay in the projection.
- **R6 Cancelling a job** (human, 2026-12-27): the Owner cancels an AKTİF or TAMAMLANDI job after a
  confirmation that names how many pending lines and what amount will be cancelled — also when
  none is left ("0 satır, ₺0", G1). The job
  becomes İPTAL; its BEKLİYOR and GECİKTİ lines become İPTAL (BR-9) — still listed in the plan, but
  no longer overdue, remaining or projected; TAHSİL EDİLDİ lines stay unchanged. Nothing can be
  collected on an İPTAL job.
- **R7 Final states:** TAMAMLANDI cannot go back to AKTİF; İPTAL is final (BR-8, with the
  TAMAMLANDI → İPTAL step of R6).
- **R8 What the screens show:** the plan table shows a collected line as "TAHSİL EDİLDİ" with its
  collection date ("12 Ocak 2027") and note, a cancelled line as "İPTAL"; the totals row, the list's
  "Tahsil edilen" and "Kalan" columns and the list header's overdue amount follow the collections;
  "Kalan" leaves out İPTAL lines. The list's state column shows AKTİF, TAMAMLANDI or İPTAL; the
  header's active totals count AKTİF jobs only.
  The list header's "this month's planned" and the job card's "this quarter's planned" leave out
  İPTAL lines and keep TAHSİL EDİLDİ ones (G3). Sales sees the collection dates and notes of its
  own jobs, read only (G6).
- **R9 Access** (human, 2026-12-27): collecting — Owner and Finance; undoing, completing,
  cancelling — Owner only. Sales sees its own jobs read only; the Viewer sees no job. A job or line
  the caller may not see is "not found"; an action the caller's role may not take is "forbidden".
  The organization comes only from the session.
- **R10 Formats:** money and months as 0007 (R9); dates as "12 Ocak 2027"; the date field as
  "GG.AA.YYYY".
- **R11 Job not found** (B-35, human 2026-12-27): a job address the caller may not see or that does
  not exist shows a not-found state ("İş bulunamadı" / "Bu iş yok ya da görme yetkiniz yok." with a
  link back to İşler ve Gelir), not the connection error; the service answer stays the same as
  for an unknown id.

## User experience
- **Flow A (collect):** İşler ve Gelir → job → a BEKLİYOR/GECİKTİ line's "Tahsil et" → date,
  amount, note → "Tahsilatı kaydet" → the plan table and totals refresh; a partial collection shows
  the new BEKLİYOR line under the collected one.
- **Flow B (undo):** a TAHSİL EDİLDİ line's "Geri al" → confirmation → the line is pending again.
- **Flow C (complete / cancel):** job detail → "İşi tamamla" or "İşi iptal et" → confirmation →
  the job card shows the new state.
- **States:** collect dialog (full, partial preview "₺X tahsil edilir, ₺Y BEKLİYOR kalır", field
  errors); job detail with collected, partial and cancelled lines; TAMAMLANDI and İPTAL job; cancel
  confirmation; undo confirmation; Finance's view (collect only, no state actions); Sales' view
  (no actions); "already collected" and "job cancelled" refusals; loading and error as 0007.
- **Messages:** success — "Tahsilat kaydedildi: <dönem>, ₺X (<tarih>). Kalan ₺Y aynı dönemde
  bekliyor." (partial) · "Tahsilat kaydedildi." · "Tahsilat geri alındı." · "İş tamamlandı. Bekleyen
  satırlar tahsil edilmeye devam eder." · "Bu iş iptal edildi. Bekleyen satırlar iptal edildi; tahsil
  edilenler değişmedi. Tahsilat kaydedilemez." (banner on an İPTAL job). Partial preview — "₺X
  TAHSİL EDİLDİ olur, kalan ₺Y <dönem> döneminde BEKLİYOR satır olarak kalır. Tahsilat <ay>'ya
  sayılır." Field errors — "Tahsilat tarihi bugünden sonra olamaz." · "Tahsilat tarihi en erken
  <GG.AA.YYYY> olabilir." · "Tutar 0’dan büyük olmalı." · "Tutar satır tutarını (₺X) aşamaz." ·
  "Tutar en fazla 2 ondalık basamak olabilir." · "Not en fazla 500 karakter olabilir." Refusals —
  "Bu satır zaten tahsil edilmiş; plan güncellendi." · "Bu iş iptal edilmiş; tahsilat
  kaydedilemez." · any other state changed meanwhile (complete/cancel/undo race) — "İşin durumu
  değişti; sayfa yenilendi." Confirmations — undo: "Tahsilatı geri al?" / "Tahsilat silinir; satır
  yeniden bekleyen olur (dönemi bittiyse GECİKTİ). Tarih ve not temizlenir. Bölünmüş satırlar
  birleştirilmez."; complete: "İşi tamamla?" / "İş TAMAMLANDI olur. Bekleyen <n> satır (₺X) tahsil
  edilmeye devam eder ve gecikmede görünmeye devam eder. Tamamlanan iş yeniden AKTİF yapılamaz.";
  cancel: "İşi iptal et?" / "<n> bekleyen satır, ₺X iptal edilir; gecikmeden, kalandan ve
  projeksiyondan çıkar. Tahsil edilen ₺Y değişmez. İptal geri alınamaz; iptal edilen işte tahsilat
  kaydedilemez." (n = 0 → "0 satır, ₺0 iptal edilir.").
- **Design reference:** Claude artifact "Teklif Hattı mockup",
  https://claude.ai/artifact/5vBPfjpB6x2c9JgmSPbAsG — version `1798367987-eb34` (2026-12-27,
  approved by Ekin Ilgın Tektürk), page "0008": boards CollectDetail, CollectDialog, CollectErrors,
  UndoConfirm, CompleteConfirm, CancelConfirm, JobCompleted, JobCancelled, JobsListStates,
  CollectFinance, CollectSales. The job card moves from the side column to a strip above the plan
  table. Loading and error follow the 0005 boards; the not-found state (R11) has no board and uses
  the 0007 JobsNoAccess layout with the R11 text. Another version is a spec change (R-08).
- **Accessibility:** as 0007; the dialogs keep focus and close with Escape; the partial preview
  and field errors are announced; every action is reachable by keyboard; desktop, at least 1024 px.

## Constraints & out of scope
- Sensitive area: Tenant isolation — writes to revenue lines and jobs, a new line created by a
  split, and actions on the same line or job at the same moment. Identity & access is not touched
  (the existing role checks are used).
- Split: proposed 0008 (collections, completing and cancelling) + 0009 (editing a job's lines,
  BR-12); kept as two — Ekin Ilgın Tektürk, 2026-12-27, editing has its own boundary cases.
- Money in `numeric(18,2)` ↔ `decimal`; no floating point; the frontend never computes money (the
  partial preview's remainder comes from the service).
- A request waits at most 10 seconds before the error state.
- Plan note (human, 2026-12-27): the dialog, confirmation, field error, state badge and not-found
  pieces are built once as shared interface components and used here (project review item 4).
- Out of scope: editing, adding or deleting lines (0009); merging split lines; reopening a job;
  a separate collections screen or overdue list across jobs; invoices, VAT, targets, the scorecard,
  EventLog (who collected or undid what).

## Acceptance criteria
- [x] AC-1 — Owner and Finance collect a ₺33.333,34 line in full with a date and a note: the line
  shows TAHSİL EDİLDİ, the date and the note; the totals row, the list's "Tahsil edilen"/"Kalan" and
  the header's overdue amount change by exactly that amount.
- [x] AC-2 — Partial: ₺10.000 of a ₺33.333,34 line gives a TAHSİL EDİLDİ ₺10.000 line and a
  BEKLİYOR ₺23.333,34 line in the same month; amounts ₺0, negative, ₺33.333,35 and three decimals
  are refused; ₺0,01 and ₺33.333,33 accepted; after any sequence of collections the lines add up
  exactly to the contract amount.
- [x] AC-3 — Date: today and the first day of the month 12 months back accepted, tomorrow and the
  last day of the month 13 months back refused, in the organization's time zone (tested for
  Europe/Istanbul and America/New_York at the same instant); a 3 January collection of a December
  line counts in January.
- [x] AC-4 — The same line collected twice, also two requests at the same moment, ends with one
  collection; the other is refused and writes nothing. The same holds for an undo and a collection
  of the same line, and for a complete and a cancel of the same job (G4). A collection and a cancel at the same moment
  leave either a collected line on an İPTAL job or an İPTAL line — never both, never a lost write.
- [x] AC-5 — Undo: the Owner undoes a collection; the line is BEKLİYOR (GECİKTİ when its month has
  ended) without date or note and the totals return; undo on an İPTAL job, by Finance, Sales or the
  Viewer is refused and writes nothing.
- [x] AC-6 — Complete: the Owner completes an AKTİF job; it shows TAMAMLANDI, its pending lines
  stay collectable and overdue; completing again or completing an İPTAL job is refused.
- [x] AC-7 — Cancel: the confirmation names the pending line count and amount; after it the job is
  İPTAL, its pending lines İPTAL and out of overdue and remaining, its collected lines unchanged;
  collecting on it and cancelling it again are refused.
- [x] AC-8 — Access: Finance collects but gets "forbidden" for undo, complete and cancel; Sales and
  the Viewer get "forbidden" for every action (Sales "not found" on another's job); no, expired or
  altered sign-in gets "unauthorized" and writes nothing.
- [x] AC-9 — Tenant isolation: another organization's job and line ids give the same "not found"
  as unknown ids on every action; a line id of another job of the same organization in a job's
  address is "not found"; a split line belongs to the same organization and job; the tables keep
  row-level security for the application role.
- [x] AC-10 — The screens match the 0008 boards: the collect dialog with field errors and the
  partial preview, collected, partial and cancelled lines, TAMAMLANDI and İPTAL jobs, both
  confirmations, Finance's and Sales' views, the refusal messages; every dialog can be completed
  with the keyboard alone.
- [x] AC-11 — A job address that does not exist, or belongs to another organization or (for Sales)
  to another person, shows "İş bulunamadı" with the link back, never the connection error; the
  service answer is identical for all three (B-35).

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (after approval only the status changed) |
| Fix rounds | 3 |
| Review findings: real / noise / deferred | review 10 / 2 / 1 · VERIFY 1 / 2 / 1 · plan check 13 / 3 / 0 |
| Regressions introduced | 0 (the BUILD CI red was a test race, not a code fault) |
| Bugs escaped to production | not yet in production |
