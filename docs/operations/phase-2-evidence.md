# Staff administration delivery evidence

| Slice | Backend | Desktop / mobile web | Android / deployment |
|---|---|---|---|
| Operator-only enrollment and named Platform Admin login | Fresh + previous-schema PostgreSQL tests, concurrent bootstrap/verification, replay, throttle, CSRF, expiry, recovery, revocation and audit. No resident credential grants access. | Real local HTTPS and disposable PostgreSQL, commit `577e43b`: English 1366×900 and Telugu 360×800 Chrome. Sign-in, reload, refusal, retry, logout and CSRF denial passed. Staff logout left the resident session intact. | Web-first operations UI. Not hosted, installed or device-tested. |
| Platform Admin changes to Village Admin assignments | PostgreSQL HTTP tests including eligibility, stale/concurrent decisions, loss of staff authority while waiting on the lock, recent sign-in, idempotency and audit. | Chrome at 1280×800 and 360×800: grant, retry, stale result, replace, revoke, reauthentication and history against simulated assignment responses. Real HTTPS static page, CSRF and anonymous 401 checked separately. This is not an authenticated browser-to-DB role-change test. | Shared backend. No native controls or device claim. |

The [operator manual](../../services/api/STAFF-ACCESS.md) defines privileged access; the [owner checklist](hosted-preview-checklist.md) remains pending. Do not confuse a Village Admin assignment with an authenticated staff session. Village activation/publication management, content review, moderation and private business support are not enabled by this slice.

### Village workspace

Operator-enrolled village staff credentials are tied to a canonical user, independent of phone sign-in. Scope is the intersection of current account/enrollment, resident relationship, village grant and active published LGD hierarchy. PostgreSQL HTTP tests cover platform management denials, concurrent revocation and competing edits. Staff writes public plain text into `community.village_descriptions`, never official geography.

The English/Telugu Next editor and resident directory were exercised in six isolated Chrome runs at 1280×800 and 360×800 with simulated API responses (failure/retry, stale writes, session expiry, role changes, empty and plain-text rendering). These browser runs are not real browser-to-PostgreSQL edits. The resident description uses the shared Expo screen. Current APK build, install, on-device testing and screen-reader evidence are pending; this is not a hosted deployment. Pending Phase 2: reviewed contacts/consent, platform activation/publication workflow, broader authorized audit views, and full real-browser assignment-to-edit rehearsal. Content moderation and review queues depend on the later content slices.

### January 1 sprint checkpoint

- Source `e0775d9`: real local HTTPS browser → PostgreSQL Platform Admin assignment → Village Admin confirmation/login → scoped public description → revoke with editor open; persisted state and audit matched. [Connected rehearsal](connected-admin.md).
- Directory: `ReviewedInstitutionalContacts` adds revision history only. Drafts and corrections require a cited government institutional office line; another assigned staff member must review before separate publication. Public pages omit withdrawn, expired or overdue entries. No resident identity lookup, real contact data, migration on a hosted DB or change to LGD. Backend lifecycle and authorization verified with disposable PG19; staff + resident browser workflow tests use intercepted responses. Android bundle exported, not installed.
