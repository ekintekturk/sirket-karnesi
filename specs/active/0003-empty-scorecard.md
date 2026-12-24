# Spec 0003 — Empty scorecard screen

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Self-critique: done — gaps folded in, approved with the spec by Ekin Ilgın Tektürk, 2026-12-24
- Supersedes: 0001/AC-1 and 0001/AC-3 in what the user sees — the "Sistem hazır" screen is removed
  (human, 2026-12-23); the status service itself stays and keeps answering (smoke job, spec 0004)

## Intent
After signing in, the user lands on the scorecard, the product's opening screen, and sees at a
glance which organization and month they are in and that there is no data yet. It closes the first
vertical slice: sign-in, tenant, authorization, screen. The "Sistem hazır" screen of the walking
skeleton goes away; the scorecard takes its place. Deliberately not done: any figure, card or
chart. Showing the cards would settle early which role sees which part (B-1, which stays for the
filled-scorecard spec — human, 2026-12-23).

## Requirements
- **R1** The scorecard is the opening screen after sign-in, for all four roles, and the only screen
  the signed-in user reaches from the menu's "Karne" item. The "Sistem hazır" screen no longer
  appears anywhere; the service's own readiness answer stays available as today.
- **R2** It shows the organization's name, the user's name and role (in Turkish: Owner "Sahip",
  Sales "Satış", Finance "Finans", Viewer "Görüntüleyici"), and the current period as a Turkish
  month name and year ("Aralık 2026").
- **R3** The organization is always the one of the signed-in user's session. An organization named
  in the request, in any form, is ignored; the user can never receive another organization's
  scorecard (human, 2026-12-23).
- **R4** The current period is the month of the organization's time zone at the moment of the
  request, computed by the service, never by the browser (human, 2026-12-23).
- **R5** With no data the screen says so and what will fill it, with the agreed message; it shows no
  figure, card or chart.
- **R6** Without a session the screen is not reachable and the service returns no scorecard data.

## User experience
- **Flow:** sign-in → scorecard (empty state) → sign out. No session, or a session that ends →
  sign-in (as in 0002).
- **States:** loading · empty (the success state of this slice) · error with "Yeniden dene" · no
  permission: does not occur, all four roles may read; no session leads to sign-in.
- **Empty message (to approve):** heading "Henüz karne verisi yok", text "Teklif, iş ve tahsilat
  kayıtları eklendikçe kurumunuzun karnesi burada oluşacak." — as in the design.
- **Error message:** the one of 0001 ("Servise ulaşılamıyor" / "Şu an sunucuya bağlanamıyoruz.
  Birkaç saniye sonra yeniden deneyin." / "Yeniden dene"), no technical detail.
- **Design reference:** Claude artifact "Şirket Karnesi: boş karne ekranı (spec 0003)",
  https://claude.ai/artifact/GzKoegp7ENXLtkBjzfh6Y2 — version `1797762098-2d32` (2026-12-20), boards
  Main (Owner), Viewer, Loading, Error, Phone; still the live version on 2026-12-24. The link opens
  the newest version; another version is a spec change (R-08).
- **Accessibility:** as in 0001 and 0002; the empty message is a heading with text, not an image;
  loading and the empty state are announced; "Yeniden dene" and "Çıkış yap" work by keyboard.

## Constraints & out of scope
- Sensitive area: Identity & access
- Sensitive area: Tenant isolation
- Response time: the service answers the scorecard in under 2 seconds, measured after one warm-up
  request; the measured time is reported with the evidence (human, 2026-12-23).
- A request waits at most 10 seconds before the error state (as 0001).
- Decided for the plan (human, 2026-12-23): the scorecard comes from its own read, `GET
  /api/scorecard`, which takes no organization from the request.
- Out of scope: hero figures, charts, overdue list, projection, caching, role filtering (B-1),
  other menu items (they stay "Yakında" as in 0001), organization or user settings.

## Acceptance criteria
- [ ] AC-1 — After sign-in each of the four roles lands on the scorecard and sees the empty state
  with their own name and role label of R2; the "Sistem hazır" screen is shown at no point.
- [ ] AC-2 — The header shows the signed-in user's organization; a user of A who sends B's id as
  organization or tenant in a header, the query or the body still receives A's name and never B's.
- [ ] AC-3 — The period follows the organization's time zone, not the server's or the browser's:
  at 23:30 on 30 November Istanbul time it is "Kasım 2026", at 00:00 on 1 December "Aralık 2026";
  at 23:59 on 31 December "Aralık 2026", at 00:00 on 1 January "Ocak 2027"; an organization in
  another time zone (e.g. America/New_York) at the same instant gets its own month.
- [ ] AC-4 — The empty state shows exactly the approved message and no figure, card or chart.
- [ ] AC-5 — While loading, the loading state is shown and announced.
- [ ] AC-6 — With the service unreachable, failing or slower than 10 seconds, the error state is shown
  without technical details; "Yeniden dene" reaches the empty state once the service answers,
  without reloading the page.
- [ ] AC-7 — Without a session, or with an expired or altered one, opening the scorecard address
  leads to sign-in and the service returns no scorecard data.
- [ ] AC-8 — At 390 px width everything is readable without horizontal scrolling, a long
  organization name included.
- [ ] AC-9 — The service answers the scorecard in under 2 seconds after one warm-up request; the
  measured time is recorded with the evidence.
- [ ] AC-10 — The service's readiness answer still reports ready when the service and the database
  are up, as today.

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
