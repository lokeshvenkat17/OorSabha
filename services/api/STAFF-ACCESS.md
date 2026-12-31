# First platform staff assignment

This backend slice has one named PlatformAdmin slot. No phone, resident relationship, preview persona, HTTP registration, village-admin grant, or default password can open it. The slot survives revocation. Do not delete the row or downgrade/reapply the migration to reopen it.

## Operator setup (Unix, on a trusted host)

Use a named operator OS account, an encrypted private volume, trusted path ancestors, and an authorized database connection injected as `ConnectionStrings__Villora` by the secret manager. Keep DB and private-key access restricted: these privileges control recovery. The operator identifier and reason ticket are audit labels, not proof of operator identity. Restrict shell access and retain independent named access logs. Do not use a shared OS account, CI artifacts, chat, recordings, shell tracing, or a web-served directory for enrollment.

From the repository root, in zsh/bash, set `STAFF_PRIVATE` to a **new absolute directory on the private volume**. For a new installation only:

```sh
set +x
umask 077
mkdir -m 700 "$STAFF_PRIVATE"
export Staff__KeyFile="$STAFF_PRIVATE/seed-key.pem"
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072 -out "$Staff__KeyFile"
chmod 600 "$Staff__KeyFile"
```

Never regenerate over an existing key. Mount this PKCS#8 private key read-only for the API, mode 0400/0600 in its own 0700 directory. Distribute the key separately from the database and back it up privately. Seed encryption uses RSA-OAEP-SHA256. API and CLI need the same key. Set `Staff__Origin` on the API to the exact external HTTPS origin (e.g. `https://staff.example.invalid`), without a path or trailing slash. TLS must terminate at the API or its trusted ingress; never expose a forwarded-header-trusting origin server directly. No staff HTTP access is intended without these settings. Keep clocks synchronized.

## Commands

Build and release migrations through the existing controlled process. Run migration commands only against a confirmed authorized target; never use a shared database for rehearsal.

```sh
dotnet build services/api/Villora.slnx
api=services/api/src/Villora.Api
dotnet run --no-build --no-launch-profile --project "$api" -- migrate
dotnet run --no-build --no-launch-profile --project "$api" -- staff bootstrap named-admin named-operator TICKET-123 "$STAFF_PRIVATE/enrollment"
```

Arguments after `staff`: `ACTION STAFF_NAME OPERATOR_ID REASON_TICKET [ABSOLUTE_FILE]`. Identifiers are case-sensitive ASCII, 1–64 characters, start alphanumeric, then alphanumeric, dot, hyphen or underscore. Use an actual individual and an approved reason ticket. No secret belongs in an argument. Exit 0 = committed, 1 = refused/error, 2 = invalid invocation. There is no success output from the command.

Bootstrap creates a **new** owner-only file (never overwrites). Privately transfer it to the named admin. Line 1 is a generated 256-bit password for their password manager. Line 2 is a Base32 seed for their authenticator (TOTP, SHA-1, six digits, period 30 seconds). Never pipe either to a terminal or log. Until confirmation, neither credential grants access. Within 15 minutes, have the admin provide the current authenticator code privately; use secure input/file transfer to write just the six digits into a fresh 0600 file on the private volume, not a shell command line. Then run:

```sh
dotnet run --no-build --no-launch-profile --project "$api" -- staff confirm named-admin named-operator TICKET-123 "$STAFF_PRIVATE/confirmation"
```

The confirmation step consumes the code. Wait for the next authenticator step before login. Dispose of the transfer and confirmation files (including editor copies) under your private-volume disposal policy. If the command failed after creating a file, treat it as sensitive even if the DB transaction did not commit. Never use a stale bundle. Use a new output filename for each attempt.

```sh
# After independent identity verification and documented approval:
dotnet run --no-build --no-launch-profile --project "$api" -- staff recover named-admin named-operator TICKET-456 "$STAFF_PRIVATE/replacement"
# Transfer new factors, then confirm with a fresh code file as above.
# Permanent removal, NOT the first step of recovery:
dotnet run --no-build --no-launch-profile --project "$api" -- staff revoke named-admin named-operator TICKET-789
```

Recovery works on a pending or confirmed assignment, not a revoked one. On commit it replaces both factors, clears the prior session, and requires fresh enrollment confirmation. It can use a replacement key for this singleton if the old key is lost; coordinate the API key mount before confirmation. Revocation invalidates access on the next request and erases the stored credentials. A replacement holder requires the separately authorized [operator succession workflow](../../docs/operations/platform-succession.md). Audit events use the existing insert-only application recorder in the same transaction, with platform role scope, named target, actor, reason and correlation ID. Protect the audit schema from runtime UPDATE/DELETE and apply the project's retention policy at deployment.

## HTTP contract

All routes require HTTPS and the configured host. Both POSTs require the browser's exact `Origin: <Staff__Origin>` **and** `X-Staff-Request: 1`; missing or cross-origin CSRF headers return 403. Do not enable credentialed cross-origin writes. Responses use `Cache-Control: no-store`.

| Method and route | Input | Success |
|---|---|---|
| `POST /api/v1/admin/login` | `application/json` object with string fields `name`, `password`, `code` (six ASCII digits, preserve leading zeros); no extra fields | 204, empty body; `Set-Cookie: __Host-oorsabha_staff=…; Path=/; Secure; HttpOnly; SameSite=Strict` with expiry |
| `GET /api/v1/admin/me` | Staff cookie only | 200 `{"name":"named-admin","role":"PlatformAdmin"}` |
| `POST /api/v1/admin/logout` | Staff cookie; empty body | 204, session revoked and cookie expired |

No bearer, refresh token, resident cookie, or sliding expiry. Only the digest of the random 256-bit session token is persisted. One session at a time, 15-minute absolute lifetime. Every protected request checks the current assignment. High-impact assignment writes additionally require a login no more than five minutes old. Invalid credentials, replay, disabled/pending assignment, throttled attempts and missing/expired sessions return generic 401 Problem Details. Malformed JSON/unknown fields: 400; unsupported login media type: 415. The database serializes consumption of the TOTP time-step (current ±1) and issuance of the session. After confirmation the singleton has a shared budget of six credential checks per five minutes across processes and names; this bounds guessing but repeated attempts can temporarily deny staff login. Operator recovery is not a public throttle reset.

## Manage VillageAdmin assignments (PlatformAdmin only)
Release migration `20261231204430_VillageAdminAssignments` through the controlled migration step above. It adds empty administration tables and a nullable strong-login timestamp. It does not import assignments, modify LGD, or change any resident session. A staff cookie issued before migration must sign in again before writing. Never edit the assignment tables manually. Restrict runtime UPDATE/DELETE on `administration.village_admin_changes` as on the audit table.

Use `/api/v1/admin/villages/{villageId}/admins` as the base path, with the canonical village UUID. The village must be active in `Community:ActiveVillageCodes`, published in the current geography scope, and present with its ancestors. The selected village and client-supplied actor or role have no authority. Use the named staff cookie over the configured HTTPS origin on **every** request.

| Request (relative to base path) | Result |
|---|---|
| `GET /eligible?q=Te` | Up to 20 display-name prefix matches (case-sensitive, 2–64 trimmed characters). Returns only `userId` and `displayName` for active, enrolled residents with an unrevoked relationship here and no current assignment here. Never search by phone. |
| `GET` | Current assignments (`items`, `page`) plus the village-wide `ETag`, including when empty. No mandatory expiry. List by assignment, not by sign-in eligibility; disabled targets can still be removed. |
| `POST /changes` | Strict JSON below. A 200 receipt gives the new version, added/removed user IDs, staff actor, UTC time, reason and correlation ID. Replacement removes only the named outgoing admin; other admins stay assigned. |
| `GET /history` | Private change receipts in descending version order. Both lists accept `limit` (1–50, default 20) and an opaque `cursor`; use `page.nextCursor`. Restart an active list if changes invalidate its cursor. |

For **all staff POSTs**, first `GET /api/v1/auth/csrf`, retain its context cookie, and send the returned `csrfToken` as `X-CSRF-Token`, plus exact `Origin` and `X-Staff-Request: 1`. For changes, also send `Content-Type: application/json`, `If-Match` exactly as returned by the current list (including quotes), and a new random UUID `Idempotency-Key`. Login with password and a fresh authenticator code before the five-minute window elapses if needed. There is no refresh or step-up via a resident account.

```json
{"added":"<incoming-user-uuid>","removed":null,"reason":"TICKET-123"}
```
Use `added: null` plus `removed` to revoke, or two **different** IDs to replace. Use only a reason ticket (1–64 ASCII characters, starts alphanumeric; dots, underscores and hyphens allowed), never phone numbers, evidence or credentials. Incoming IDs must still be eligible. An outgoing ID must currently be assigned in this village, even if no longer eligible for a new grant.

After a timeout retry the same body, ETag and key. Once reauthorized, an exact retry returns the original receipt, even if the set has since changed; it does not repeat the change or audit entry. Keys remain reserved to the actor in change history. Do not interpret a replay receipt as the current roster. Missing ETag: 428. Stale ETag: 412 (reload and review before a new decision). Reused key with changed inputs, duplicate grant or absent outgoing assignment: 409. Invalid payload/key/paging: 400. Unavailable village/incoming resident: 404. Invalid staff session: 401. CSRF/origin failure or insufficiently recent authentication: 403. No write on refusal.

## VillageAdmin workspace (backend)

`20261231211110_VillageStaffWorkspace` adds empty `administration.village_staff` and `community.village_descriptions` tables. A resident session never inherits staff permissions. Platform and village credentials have separate sign-in routes and database keys. Do not enroll a second platform admin to grant village access.

Use the operator configuration above **and the API's current geography publication and active-village configuration**. Verify the named person and canonical existing user UUID independently. The operator syntax is:

```text
staff village USER_UUID bootstrap STAFF_NAME OPERATOR TICKET /absolute/private/new-bundle
staff village USER_UUID confirm   STAFF_NAME OPERATOR TICKET /absolute/private/code-file
staff village USER_UUID recover   STAFF_NAME OPERATOR TICKET /absolute/private/new-replacement
staff village USER_UUID revoke    STAFF_NAME OPERATOR TICKET
```

Use the same private file handoff and cleanup procedure as for platform staff. One name and credential per canonical user. Provision, confirm and recover require at least one live manageable assignment. Recovery replaces both factors and immediately ends the existing session. Revoke works even after all assignments are gone; it permanently closes this credential. Removing or replacing an assignment removes only that village's access. Never use the platform-only singleton key replacement procedure without also planning recovery of all village credentials encrypted with that key.

| Endpoint under `/api/v1` | Contract |
|---|---|
| `POST /admin/workspace/login` | Same name/password/code JSON, origin, CSRF and private staff cookie as platform login. Per-credential durable attempt and TOTP replay checks. No enrollment endpoint. |
| `GET /admin/me`, `POST /admin/logout` | Shared cookie inspection and sign-out. Village staff return role `VillageAdmin`; they cannot use platform roster, eligible search, history or changes. |
| `GET /admin/workspace/villages` | Current assignments with active relationship, account, enrollment and active published LGD hierarchy. Returns `[{villageId,nameEn,nameLocal}]`. |
| `GET /admin/workspace/villages/{villageId}/description` | `{villageId,description,version}` and quoted `ETag`. Empty text/version zero before first edit. |
| `PUT /admin/workspace/villages/{villageId}/description` | Requires exact `If-Match`, staff write headers (including CSRF), and MFA within five minutes. JSON: `{"description":"plain public text","reason":"TICKET-123"}`. Maximum 2,000 UTF-16 code units; no control characters. Empty text clears the description. Returns new representation and ETag. |
| `GET /villages/{villageId}/description` | Public read only in the active published village scope. No staff names, contacts, private evidence or LGD edits. Render description as plain text. |

Missing precondition: 428. Stale ETag (including retry after an already committed write): 412. Reload before another edit. Inaccessible village: 404; invalid staff cookie: 401. Description and audit are written together. The actor comes from the cookie, not the payload. The responsive `/admin/` portal offers Village Admin sign-in and the assigned-village description editor. Role routing follows the authenticated server response. The Expo village information page reads public text only.
