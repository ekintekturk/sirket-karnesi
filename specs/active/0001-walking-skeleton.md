# Spec 0001 — Walking skeleton

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0001-plan.md`
- Self-critique: done

## Intent
The product owner wants the thinnest slice that runs end to end before any feature is built: a
browser opens the application shell, the shell reaches the service, the service reaches the
database. The slice also proves, on real tenant data (organizations and their users), that one
organization can never read or write another's. Success: a developer starts everything with one
command, the isolation proof runs on every change, and the project's verification contract checks
real code instead of passing empty. Deliberately not done here: signing in (spec 0002), the
scorecard screen (spec 0003), any quote, job, expense or target, and any deployment.

## Requirements
- **R1** The whole application starts locally with one documented command from a clean clone, given
  the documented prerequisites and locally supplied secrets.
- **R2** The application shell shows the product's navigation (Karne, Teklif Hattı, İşler ve Gelir,
  Giderler, Hedefler, Ayarlar) and whether the system is ready. Only "Karne" is active.
- **R3** Organizations and users exist as tenant data. A user belongs to exactly one organization
  and has exactly one role: Owner, Sales, Finance or Viewer.
- **R4** Data of one organization is never readable or writable in the context of another, even if
  the application's own filtering is bypassed.
- **R5** Work on tenant data without a tenant context never succeeds: the database yields nothing
  and the application fails with an error.
- **R6** An operator can create an organization and its users with a command; there is no sign-up.
- **R7** The boundaries in `docs/architecture.md` "Forbidden dependencies" hold and are checked.
- **R8** The verification contract runs real steps in both profiles and turns red on a defect.
- **R9** Every request can be followed from the service to the database in a local trace viewer,
  without personal data in the trace.

## User experience
- **Flow:** the user opens the application address → the shell appears at once while the system
  status is checked → "Sistem hazır", or an error with "Yeniden dene". No sign-in in this slice; the
  shell shows no organization or user data.
- **States:** loading · ready (success) · error (service or database unreachable). Empty and no
  permission do not apply: the shell shows no data and has no protected content until 0002.
- **Design reference:** Claude artifact "Şirket Karnesi: uygulama kabuğu (spec 0001)",
  https://claude.ai/artifact/Si2jPNSpieyFyN3kPXNvsZ — approved version `1797762096-347a`
  (2026-12-20). Frames: Hazır, Yükleniyor, Hata, Telefon. The link opens the newest version; a
  version other than the one named here is a spec change (R-08).
- **Accessibility:** every control reachable by keyboard with a visible focus; the active menu item
  is announced as current; status and error are announced to screen readers; text contrast at
  least 4.5:1; usable at 390 px width without horizontal scrolling.

## Constraints & out of scope
- Sensitive area: Tenant isolation
- Secrets (database passwords included) come from user-secrets or environment variables, never
  from the repository.
- Isolation is proven against a real PostgreSQL on the real `organizations` and `users` data, not
  on a test-only table.
- Redis is part of the local environment but unused; caching arrives with the real scorecard.
- The public host exists and only reports its own health; it has no quote endpoint.
- Out of scope: authentication and passwords of users (0002); scorecard content (0003); sign-up and
  invitations; subdomain tenant resolution; dashboards and alerts; cloud deployment.
- Split: the original request was split into 0001, 0002 and 0003 — Ekin Ilgın Tektürk, 2026-12-20.
- Size: 12 criteria, kept as one — Ekin Ilgın Tektürk, 2026-12-20: the isolation proof and the
  toolchain depend on each other; a further split would leave half a skeleton.
- The e2e and load (k6) steps stay planned and commented in `scripts/check.conf` until the public
  quote spec, the first work they can test.
- A user's e-mail is unique across all organizations, ignoring letter case. Accepted cost: one
  person cannot use the same e-mail in two organizations.
- Users are created without a password; 0002 adds passwords to the operator command. Only the
  database passwords are read as secrets in this slice.

## Acceptance criteria
- [ ] AC-1 — From a clean clone with the documented prerequisites and secrets, the one documented
  command starts the application; opening it shows "Sistem hazır", and that state appears only if
  the service answered and the service reached the database.
- [ ] AC-2 — While the status is being checked the shell and menu are visible and the loading state
  is shown and announced.
- [ ] AC-3 — With the service stopped, or the service running and the database stopped, the error
  state is shown without technical details; "Yeniden dene" reaches the ready state once the
  dependency is back, without reloading the page.
- [ ] AC-4 — The menu lists the six items in the stated order; "Karne" is marked current; the other
  five are shown as "Yakında" and cannot be activated by mouse or keyboard; at 390 px width the page
  does not scroll horizontally and the menu opens and closes by keyboard.
- [ ] AC-5 — With organizations A and B each having users, reading organizations and users in A's
  context returns only A's, both through the application and when the application's own filter is
  bypassed.
- [ ] AC-6 — In A's context, creating a user for B, moving a user from A to B, and changing or
  deleting B's data are refused or affect nothing; B's data is unchanged afterwards.
- [ ] AC-7 — Without a tenant context, the database returns zero rows and accepts no write on tenant
  data, and the application raises an error instead of returning an empty result.
- [ ] AC-8 — After work in A's context, the same physical database connection reused without a
  context returns zero rows; the same holds when A's work ended in an error.
- [ ] AC-9 — The account the application uses owns no table and cannot bypass isolation; isolation
  is enforced on every tenant table even for its owner; adding a tenant table without isolation
  turns the check red.
- [ ] AC-10 — The operator command creates an organization with its users and roles; run again with
  the same input it creates no duplicate; with an unknown role, or a missing secret, it stops with a
  message naming the problem (never the secret) and writes nothing. An e-mail already used in any
  organization, in any letter case, is refused the same way, without naming that organization.
- [ ] AC-11 — Each forbidden dependency of `docs/architecture.md` that can exist in this slice turns
  the check red when it is introduced, the frontend one included.
- [ ] AC-12 — Build, format, lint, type, unit, component and integration steps run in
  `scripts/check`, the quick ones also in `--fast`; a defect of each kind turns it red; a request's
  trace shows the service and database parts and holds no e-mail or name.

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
