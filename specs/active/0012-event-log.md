# Spec 0012 — EventLog: a record of money and state changes

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0012-plan.md`
- Self-critique: done
- Source: B-38 (project review, 2026-12-27, item 5)

## Intent
The Owner wants to see afterwards who changed money or a job's or quote's state, when, and from
what to what: today a collection, its undo and a job's cancellation leave no trace, and an undo even
erases the collection's date and note. Success: every action that changes money or a state leaves
an entry nobody can change or delete, and the Owner reads it on the job or quote it belongs to.
Recording starts with this spec; earlier actions get no made-up entries. Deliberately not done here:
target history (BR-16, the Targets spec builds on this record), security events (B-21), the
KVKK retention period (B-4), an organization-wide list, search or export.

## Requirements
- **R1 What is recorded** (human, 2026-12-29): each of these actions writes one entry when it
  succeeds — on a job: opening the job (from a won quote or directly), collecting a line (full or
  partial), undoing a collection, completing the job, cancelling the job; on a quote: sending it,
  handing it to another responsible user, closing it as won, lost or abandoned. Adding a revision
  writes no entry: revisions already keep who and when (BR-5). An action that is refused writes
  nothing. Winning a quote that opens a job writes two entries: "won" on the quote and "opened"
  on the job (BR-7; self-critique G5). Handing a quote to its current responsible user changes
  nothing and writes no entry (G6).
- **R2 What an entry holds** (human, 2026-12-29): who did it (the signed-in user), when (date and
  time), which action, which job or quote and, for a line action, which line (its month), and the
  values before and after that the action changed:
  - job opened: contract amount, allocation template, start month, and the quote number when it
    came from a quote;
  - collection: the line's amount, the collected amount, the collection date and note; for a
    partial collection also the amount left on the new pending line;
  - collection undone: the collection date, amount and note that were cleared;
  - job completed: the number and amount of pending lines that stay collectable;
  - job cancelled: the job's state before, the number and amount of lines cancelled, and the
    collected amount that stays;
  - quote sent: the revision and amount sent;
  - quote handed over: the previous and the new responsible user;
  - quote won / lost / abandoned: the latest revision and amount, and for lost the reason (BR-6).
  No IP address or browser information is recorded (human, 2026-12-29). The entry keeps the user,
  not the user's name: the history shows the user's current name (G4).
- **R3 Together or not at all** (human, 2026-12-29): the action and its entry succeed together; if
  the entry cannot be written, the action is not applied and the user sees the action's existing
  error state. There is never a change without its entry, nor an entry without its change.
- **R4 Append-only** (docs/domain.md, invariants): no user — the Owner included — and no screen
  can change or delete an entry. A later action never rewrites an earlier entry: undoing a
  collection adds an entry and the collection's entry stays.
- **R5 No back-filled history** (human, 2026-12-29): actions done before this spec ships get no
  entries. The history shows the date from which the record is kept: the day this spec goes live,
  or the organization's creation day when it was created later (G3).
- **R6 Where it is read** (human, 2026-12-29): a "Geçmiş" section on the job detail and on the
  quote detail lists that job's or quote's entries, newest first. Each entry shows the date and time
  in the organization's time zone, the user's name, the action in words and the before/after
  values. The latest 50 entries are shown; "Daha fazla göster" loads the next 50 and disappears
  when no older entry is left (G2).
- **R7 Who reads it** (human, 2026-12-29): the Owner reads every job's and quote's history;
  Finance reads job histories; Sales reads the history of its own quotes only; Viewer reads none.
  A role that cannot read a history does not see the section. A job or quote the user cannot see
  stays not found (404), as today.
- **R8 Isolation:** an organization's entries are never readable by another organization, and an
  entry always belongs to the organization of the job or quote it describes.

## User experience
- **Flow:** job detail or quote detail → the "Geçmiş" section below the existing content → the
  list of entries, newest first.
- **States:** entries listed; empty (no entry yet) — "Henüz kayıt yok. Geçmiş <GG.AA.YYYY>
  tarihinden itibaren tutulur; öncesindeki işlemler burada görünmez."; the same "kept since" note
  under a non-empty list; loading and error as the detail page; no permission — the section is
  absent.
- **Entry texts** (one line each; values in the existing formats, money as "₺1.234,50"):
  - "İş açıldı — ₺X, <şablon>, başlangıç <ay>" (+ " — TKF-… teklifinden" when from a quote)
  - "Tahsilat — <dönem> satırı: ₺X tahsil edildi (<tarih>)" (+ "; kalan ₺Y aynı dönemde bekliyor"
    for a partial one; + the note on a second line when there is one)
  - "Tahsilat geri alındı — <dönem> satırı: ₺X (<tarih>) silindi" (+ the cleared note)
  - "İş tamamlandı — bekleyen <n> satır (₺X) tahsil edilmeye devam eder"
  - "İş iptal edildi — <n> satır (₺X) iptal edildi; tahsil edilen ₺Y değişmedi"
  - "Teklif gönderildi — R<n>, ₺X" · "Teklif devredildi — <eski> → <yeni>"
  - "Teklif kazanıldı — R<n>, ₺X" · "Teklif kaybedildi — R<n>, ₺X, neden: <neden>" ·
    "Teklif bırakıldı — R<n>, ₺X"
- **Design reference:** none — the flow above and the entry texts are the design (human,
  2026-12-29, G1).
- **Accessibility:** the section has a heading reachable by keyboard and screen reader; entries are
  a list; desktop, at least 1024 px, as 0007.

## Constraints & out of scope
- Sensitive area: Tenant isolation — a new tenant-owned record written inside existing money
  actions and read on two detail pages (human, 2026-12-29: the tag stays until B-39 is decided).
- Split: proposed 0012 (recording) + a later spec (reading); kept as one — Ekin Ilgın Tektürk,
  2026-12-29, the record is proven through its reading (G7).
- Money in `numeric(18,2)` ↔ `decimal`; the frontend never computes money; entry values come from
  the service.
- The record is append-only (docs/domain.md); KVKK retention (B-4) does not apply — no IP or
  browser data is stored.
- Out of scope: target history (BR-16, Targets spec); security events (B-21); public-link views and
  approvals (written by the public approval spec when it is built); quote creation and revisions
  (they keep their own who/when); an organization-wide list, filters, search or export; back-filling
  earlier actions; B-43 (generated isolation suite — the new reads get hand-written foreign-id
  cases here).

## Acceptance criteria
- [ ] AC-1 — Each job action of R1 (open from a quote, open directly, full collection, partial
  collection, undo, complete, cancel) adds exactly one entry with the R2 values, the acting user and
  the time; the job's "Geçmiş" shows it at the top with the R2 text. Winning a quote that opens a
  job adds one entry on the quote and one on the job.
- [ ] AC-2 — Each quote action of R1 (send, hand over, won, lost with its reason, abandoned) adds
  exactly one entry with the R2 values; the quote's "Geçmiş" shows it at the top. Adding a revision
  and handing a quote to its current responsible user add none.
- [ ] AC-3 — A refused action (a validation error, a second collection of the same line, a
  collection on a cancelled job, a role without permission) adds no entry.
- [ ] AC-4 — When writing the entry fails, the action is not applied: the line, job or quote is
  unchanged and no entry exists (R3).
- [ ] AC-5 — Undoing a collection leaves the collection's entry unchanged and adds a new entry with
  the cleared date, amount and note; no path in the product changes or deletes an entry, and the
  database refuses an update or a delete of an entry.
- [ ] AC-6 — A job or quote with no entry shows the empty state with the "kept since" date (R5); a
  list shows the same note under it; nothing is shown for actions done before the spec shipped.
  With 51 entries the latest 50 show and "Daha fazla göster" loads the 51st and then disappears;
  with exactly 50 the button is absent. A renamed user's entries show the new name.
- [ ] AC-7 — Access: the Owner sees the history on jobs and quotes; Finance on jobs, not on quotes;
  Sales on its own quotes, not on others' quotes and not on jobs; Viewer on neither — the section
  is absent where the role cannot read it.
- [ ] AC-8 — Isolation: a user of organization A cannot read organization B's history through any
  read — by B's job or quote id it is not found (404); every entry carries the organization of the
  job or quote it describes.
- [ ] AC-9 — Times are shown in the organization's time zone; an entry written at 23:30 UTC on
  31 January shows 1 February 02:30 for Europe/Istanbul.
- [ ] AC-10 — Loading and error states of the section match the detail page's; the section is
  reachable and readable by keyboard and screen reader.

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
