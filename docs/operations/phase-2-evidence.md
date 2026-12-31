# Staff administration delivery evidence

| Slice | Backend | Desktop / mobile web | Android / deployment |
|---|---|---|---|
| Operator-only enrollment and named Platform Admin login | Fresh + previous-schema PostgreSQL tests, concurrent bootstrap/verification, replay, throttle, CSRF, expiry, recovery, revocation and audit. No resident credential grants access. | Real local HTTPS and disposable PostgreSQL, commit `577e43b`: English 1366×900 and Telugu 360×800 Chrome. Sign-in, reload, refusal, retry, logout and CSRF denial passed. Staff logout left the resident session intact. | Web-first operations UI. Not hosted, installed or device-tested. |
| Platform Admin changes to Village Admin assignments | PostgreSQL HTTP tests including eligibility, stale/concurrent decisions, loss of staff authority while waiting on the lock, recent sign-in, idempotency and audit. | Chrome at 1280×800 and 360×800: grant, retry, stale result, replace, revoke, reauthentication and history against simulated assignment responses. Real HTTPS static page, CSRF and anonymous 401 checked separately. This is not an authenticated browser-to-DB role-change test. | Shared backend. No native controls or device claim. |

The [operator manual](../../services/api/STAFF-ACCESS.md) defines privileged access; the [owner checklist](hosted-preview-checklist.md) remains pending. Do not confuse a Village Admin assignment with an authenticated staff session. Village activation/publication management, content review, moderation and private business support are not enabled by this slice.
