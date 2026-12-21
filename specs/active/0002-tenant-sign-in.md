# Spec 0002 — Tenant sign-in

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0002-plan.md`
- Self-critique: done

## Intent
A person working at a customer organization signs in with e-mail and password and from then on
works only inside their own organization. The organization is decided by the system from the
verified session, never by anything the browser claims. Success: the right people get in, guessing
is slowed down without letting an attacker lock others out, and a session ends when it should.
Deliberately not done: Google/Microsoft sign-in, sign-up, invitations, password reset, SSO.

## Requirements
- **R1** A user signs in with e-mail (letter case ignored) and password, and can sign out on this
  device; signing out revokes that session's renewal credential on the server.
- **R2** The tenant comes only from the verified session token. Tenant or organization information
  in a header, query or body is ignored.
- **R3** A session renews itself for at most 14 days from sign-in; access expires after 15 minutes
  without renewal. A renewal credential works once; its reuse ends the whole session family.
  Several tabs of one browser renew in turn and do not end the session.
- **R4** Guessing is slowed down without locking an account for everyone:

  | Scope | Limit | Refused for |
  |---|---|---|
  | Account + address | 5 failures | 15 minutes |
  | Account, all addresses | from the 6th failure | 1, 2, 4, then at most 8 seconds after each failure |
  | Address, all accounts | 30 attempts per minute, 100 failures per hour | until the window has passed |

  - A refusal is immediate and says how long to wait; the service never holds a request open. The
    password is not checked, and a refused attempt is neither counted nor does it extend the wait.
  - The account's own count returns to zero after a successful sign-in or 15 minutes without a
    failure.
  - An address from which the account signed in successfully in the last 30 days is exempt from the
    account-wide wait, not from the other two limits. Otherwise someone who keeps failing from many
    addresses could keep the real user out. Such an address is kept only as a keyed digest, never
    as the address itself, and is deleted 30 days after the last successful sign-in from it.
- **R4a** The address the limits use is the connecting address, or the forwarded one only when a
  configured, known proxy forwarded it; anything a client claims is ignored.
- **R5** Nothing in a sign-in answer, its timing or its limits reveals whether the e-mail exists. A
  user without a password is treated like an unknown e-mail.
- **R6** An operator command sets the initial password of the users who have none; it never changes
  an existing password. It asks for the password without showing it, or reads it from an
  environment variable; never from an argument or the organization file. 12 to 128 characters, no
  rules about character kinds. A password holding a control character (a line end such as the CR a
  Windows `.env` carries, a tab, a null) is refused with a plain message: input validation, since no
  form field can carry it and the password is never changed afterwards — not a character-kind rule
  (VERIFY round 1, L-2 — Ekin Ilgın Tektürk, 2026-12-21).
- **R7** Finding a user before the tenant is known is the only exception to the isolation of 0001:
  by exact e-mail, at most one user, returning only the user id, the organization id and the
  password hash, and usable by sign-in only.
- **R8** Failed sign-ins, refusals by a limit, reuse of a renewal credential, sign-ins and sign-outs
  are recorded as security events in the application log: kind of event, user and organization id if
  known, and a keyed digest of the address. Never the e-mail, the address itself, a password or a
  token.
- **R9** If the attempt counters are unavailable, sign-in is refused with the service error; open
  sessions continue.

## User experience
- **Flow:** any address without a session → sign-in screen → the application. Sign out → sign-in.
- **States:** restoring the session (loading, as in 0001) · empty form · validation error ·
  submitting (loading) · wrong credentials · too many attempts (one text for all limits; the form
  stays usable) · session expired · service error · success (the application opens). No permission:
  none, every role may sign in.
- **Design reference:** Claude artifact "Şirket Karnesi: giriş ekranı (spec 0002)",
  https://claude.ai/artifact/D7WwhXCE4iYwvf3urMTLff — version `1797762058-38b3` (2026-12-20). The
  brief has no sign-in screen; this design follows its visual language. The link opens the newest
  version; another version is a spec change (R-08).
- **Sign-out control:** "Çıkış yap" in the application's header, as drawn in the design of spec 0003
  (https://claude.ai/artifact/GzKoegp7ENXLtkBjzfh6Y2, version `1797762098-2d32`); the rest of that
  header comes with 0003.
- **Accessibility:** labelled fields; errors tied to their field and announced; full keyboard path;
  password managers work; contrast at least 4.5:1; usable at 390 px.

## Constraints & out of scope
- Sensitive area: Identity & access
- Sensitive area: Tenant isolation
- Policy values: `docs/security.md` "AuthN / AuthZ". Passwords and tokens are never logged.
- Out of scope: Google/Microsoft sign-in, SSO, sign-up, invitations, password reset or change,
  subdomain tenant resolution.
- Accepted cost of R8: the log does not show an attacker's real address. A lasting record comes with
  EventLog (backlog B-21).
- Accepted cost of R3: if the answer to a renewal is lost on the way, the user signs in again.
- Out of scope: a check against common or leaked passwords (backlog B-22).
- Split: proposed sign-in, renewal and attempt limits as separate specs; kept as one — Ekin Ilgın
  Tektürk, 2026-12-20, separately shipped parts would leave a sign-in without protection in between.

## Acceptance criteria
- [ ] AC-1 — With correct credentials, the e-mail in any letter case, the user enters the application
  and the service reports their own organization.
- [ ] AC-2 — Malformed e-mail or empty password shows the field errors and sends nothing.
- [ ] AC-3 — While submitting, the form is disabled and the progress is announced. On opening or
  reloading the page with a live session, loading is announced and then the application opens,
  without the form appearing.
- [ ] AC-4 — Unknown e-mail, wrong password and a user without a password give the same status,
  headers and body, and each makes exactly one password hash computation of the same cost (against a
  fake hash where there is none); this behavior is the primary proof. The limits of AC-7 and AC-8 act
  the same for an unknown e-mail. In the full profile only, the median times of 50 attempts each
  differ by at most 25 % or 20 ms, whichever is larger.
- [ ] AC-5 — A signed-in user of A who sends B's id as tenant or organization in a header, the query
  and the body, each tried separately, still gets only A's data, and nothing is written to B.
- [ ] AC-6 — A request with no, expired, altered or wrongly signed token is refused.
- [ ] AC-7 — After 5 failures an account + address pair is refused for 15 minutes with "too many
  attempts", even with the right password; afterwards the right password works. Meanwhile the
  account signs in from an address it used successfully in the last 30 days. The stored addresses
  are keyed digests only, and one unused for 30 days no longer exempts and is gone.
- [ ] AC-8 — Failures from different addresses make the account wait 1, 2, 4, 8, 8 seconds from the
  6th on; 30 attempts per minute or 100 failures per hour stop an address. Every refusal is a 429
  with a correct Retry-After, answered at once without checking the password, and neither counts nor
  extends the wait.
- [ ] AC-9 — Renewal keeps the user signed in past 15 minutes, also with two tabs renewing at the
  same time; a renewal credential used twice ends every session of its family; 14 days after
  sign-in, or on refused renewal, "session expired" is shown.
- [ ] AC-10 — Sign-out revokes the renewal credential on the server: a renewal with it afterwards is
  refused, also when sent straight to the service with a copy kept from before, and protected pages
  lead to sign-in.
- [ ] AC-11 — With the service unreachable, or the attempt counters unavailable, the service error
  state is shown, the e-mail is kept and nobody gets in; a session opened before the counters failed
  still works and renews.
- [ ] AC-12 — The operator command sets passwords entered without echo or read from environment
  variables. It refuses a password as an argument or in the organization file, a length outside
  12–128, one holding a control character, and a missing one when nobody can be asked, naming the setting and never the value; then
  nothing is written. An existing password stays unchanged.
- [ ] AC-13 — The exception of R7 returns nothing but its three values for one exact e-mail; a list,
  a pattern or another column is not available to the application account, and use of it outside
  sign-in turns the check red.
- [ ] AC-15 — A client that sends its own X-Forwarded-For, with a changing or forged value, is still
  counted as its real address: it cannot exceed the address limit of AC-8 or escape a pair block of
  AC-7. A value forwarded by a configured known proxy is used; the same header from any other sender
  is not.
- [ ] AC-14 — Each event of R8 is recorded with its fields. No password, token, e-mail or plain
  address appears in logs or traces, on success or on failure.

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
