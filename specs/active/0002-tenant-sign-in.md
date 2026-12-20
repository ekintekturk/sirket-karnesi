# Spec 0002 — Tenant sign-in

- Status: Draft
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: pending (after 0001 ships)

## Intent
A person working at a customer organization signs in with e-mail and password and from then on
works only inside their own organization. The organization is decided by the system from the
verified session, never by anything the browser claims. Success: the right people get in, guessing
is slowed down without letting an attacker lock others out, and a session ends when it should.
Deliberately not done: Google/Microsoft sign-in, sign-up, invitations, password reset, SSO.

## Requirements
- **R1** A user signs in with e-mail and password and can sign out.
- **R2** The tenant comes only from the verified session token. Tenant or organization information
  in a header, query or body is ignored.
- **R3** A session renews itself for at most 14 days; access expires after 15 minutes without
  renewal. A renewal credential works once; its reuse ends the whole session family.
- **R4** Repeated failures are slowed down per account and blocked per account + address pair, with
  a general limit per address. An account is never locked for everyone.
- **R5** A failed sign-in never reveals whether the e-mail exists.
- **R6** The operator command sets initial passwords, read from user-secrets or environment
  variables, never from the repository or the command line.

## User experience
- **Flow:** any address without a session → sign-in screen → the application. Sign out → sign-in.
- **States:** empty form · validation error · submitting (loading) · wrong credentials · too many
  attempts · session expired · service error · success (the application opens). No permission: none,
  every role may sign in.
- **Design reference:** Claude artifact "Şirket Karnesi: giriş ekranı (spec 0002)",
  https://claude.ai/artifact/D7WwhXCE4iYwvf3urMTLff — version `1797762058-38b3` (2026-12-20). The
  brief has no sign-in screen; this design follows its visual language. The link opens the newest
  version; another version is a spec change (R-08).
- **Accessibility:** labelled fields; errors tied to their field and announced; full keyboard path;
  password managers work; contrast at least 4.5:1; usable at 390 px.

## Constraints & out of scope
- Sensitive area: Identity & access
- Sensitive area: Tenant isolation
- Policy values: `docs/security.md` "AuthN / AuthZ". Passwords and tokens are never logged.
- Out of scope: Google/Microsoft sign-in, SSO, sign-up, invitations, password reset or change,
  subdomain tenant resolution.
- [NEEDS CLARIFICATION: sign-in must find a user by e-mail before any tenant is known, while 0001 makes users unreadable without a tenant; which single, audited exception is allowed?]
- [NEEDS CLARIFICATION: what are the progressive delay steps per account and the general limit per address?]
- [NEEDS CLARIFICATION: where are security events (failed sign-ins, reuse, blocks) recorded before EventLog exists?]

## Acceptance criteria
- [ ] AC-1 — With correct credentials the user enters the application in their own organization.
- [ ] AC-2 — Malformed e-mail or empty password shows the field errors and sends nothing.
- [ ] AC-3 — While submitting, the form is disabled and the progress is announced.
- [ ] AC-4 — Unknown e-mail and wrong password give the same message, status and comparable timing.
- [ ] AC-5 — A signed-in user of A who sends B's id as tenant or organization in a header, the query
  and the body, each tried separately, still gets only A's data, and nothing is written to B.
- [ ] AC-6 — A request with no, expired, altered or wrongly signed token is refused.
- [ ] AC-7 — 5 failures for an account + address pair block that pair for 15 minutes with the "too
  many attempts" state, even with the right password; the same account still signs in from another
  address; further failures from anywhere are progressively delayed.
- [ ] AC-8 — Renewal keeps the user signed in past 15 minutes; a renewal credential used twice ends
  every session of its family; after 14 days, or on failed renewal, "session expired" is shown.
- [ ] AC-9 — After sign-out the renewal credential no longer works and protected pages lead to
  sign-in.
- [ ] AC-10 — With the service unreachable the service error state is shown and the e-mail is kept.
- [ ] AC-11 — The operator command sets passwords only from user-secrets or environment variables;
  if one is missing it stops, names the missing setting and writes nothing.
- [ ] AC-12 — No password or token appears in logs or traces, on success or on failure.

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
