# OorSabha closed preview: sequential owner checklist

**Cloud setup, signing, installation and all hosted manual steps remain pending. Repository rename/ID and canonical remote verified; no repeat rename required. No deployment, build, installation or device test is attested here.** Work top to bottom using [the manual](hosted-preview.md). At a failed gate stop, record the redacted outcome, correct it and repeat. In a private release record add UTC date, operator alias and evidence for each completion. Never put phone/code pairs, DB strings, tokens, keystore material/passwords, full logs, personal order details or screenshots of secret settings here.

| Status | Step | Dependency | Responsible | Gate / evidence to retain |
|---|---|---|---|---|
| Pending | 01 · A — Approve scope | None | Product Owner | Owner, named adults, pilot villages/mandals, minimal Singapore data and ₹0 confirmed. No real SMS, payments or public registration. |
| Pending | 02 · A — Check release | 01 | Developer | Personal account/repo, approved `main` SHA, green CI, expected Blueprint service and APK artifact names. Stop on mismatch. |
| Pending | 03 · A — Check prices | 02 | Product Owner | Dated Neon and Render Free plan/region/allowance check, no card, no overage, no other resource proposed. |
| Pending | 04 · B — Prepare Mac | 03 | Developer | Clean checkout, SDK 10, git, gh account, keytool 17, secret-safe terminal/vault and six LGD inputs. Locked restore/build succeeds. |
| Pending | 05 · C — Create Neon | 04 | Product Owner | `oorsabha-preview`, Free, Singapore + PG19 confirmed together; verify branch/db/version; privately prepare separate release and runtime access. |
| Pending | 06 · D — Validate | 05 | Developer | Empty-target confirmation or encrypted backup/recovery gate; validation passes; save reviewed fingerprint. |
| Pending | 07 · D — Migrate | 06 | Developer | Correct target and SHA; controlled migration exits 0 including `AddResidentVillageSelection`. |
| Pending | 08 · D — Dry-run | 07 | Developer | Review rolled-back counts and current head; no blocking issue. |
| Pending | 09 · D — Promote | 08 | Product Owner | Reviewed fingerprint/base match; revision recorded. Only 5400 and 5406 configured for publication. |
| Pending | 10 · E — Prepare credentials | 09 | Product Owner | Unique synthetic triples and stable hash key held privately; no credential in source, notes or output. |
| Pending | 11 · E — Enroll | 10 | Product Owner | Matching `preview` subjects; resident has no staff grant. If testing commerce, partner links and commission confirmed. DB environment cleared. |
| Pending | 12 · F — Inspect Blueprint | 11 | Product Owner | One Free Docker service `oorsabha-preview`, Singapore, manual deploy, correct health path and SHA; least-privilege repo access. |
| Pending | 13 · F — Configure/deploy | 12 | Product Owner | Runtime connection, hash key and all triples entered as secrets; LocalFake off; owner-confirmed 1–3 active LGD village codes (separate from mandal publication); record deploy ID, SHA and actual HTTPS origin. |
| Pending | 14 · G — Check hosted service | 13 | Developer | Live/ready 200 and expected bodies; AP picker contains only pilot mandals. `/` loads on desktop and mobile web. |
| Pending | 15 · G — Check sign-in | 14 | Product Owner | Preview disclosure, correct identity, reload, sign-out, unconfigured number and protected-role refusals checked on both browsers. |
| Pending | 16 · H — Sign | 15 | Product Owner | Existing key verified or first key generated; encrypted backup, expected public cert SHA-256 and four Actions secrets in place. |
| Pending | 17 · H — Build | 16 | Product Owner | Approved workflow SHA, actual HTTPS origin, debug signing false; successful run ID, run-number versionCode, matching cert recorded. |
| Pending | 18 · H — Retrieve | 17 | Product Owner | `oorsabha-preview-apk` downloaded within 3 days; unzipped release APK retained privately; manifest applicationId verified as `io.github.lokeshvenkat17.oorsabha`. |
| Pending | 19 · I — Install | 18 | Product Owner | Fresh install for new ID; leave any former Villora install/data intact. Named physical device, model, OS, version, install and launch without Metro recorded; install-source permission turned back off. |
| Pending | 20 · I — Test | 19 | Product Owner | Fill matrix below against named backend, including synthetic role/order/commission flow. Record defects or untested scope. |
| Pending | 21 · I — Decide | 20 | Product Owner | Owner go/no-go with date and scope. On go, distribute only to named testers; share credentials separately and privately. |
| Pending | 22 · J — Schedule operations | 21 | Product Owner | Assign usage review, pre-release backup/rollback checks, offboarding/rotation and end-of-pilot retention review. These remain owner actions. |

## Acceptance evidence (all pending)

For each cell record EN and TE result, client/device, date and redacted evidence reference. Use **blocked** for a missing dependency, **failed** for an observed defect. A browser viewport cannot establish installed Android behavior.

| Check against the release HTTPS API | Desktop web | Mobile web | Installed Android APK |
|---|---|---|---|
| Select pilot village; Home, sign-in, persistence, sign-out; protected flow refused when signed out | Pending | Pending | Pending |
| Seller product → customer request → seller acceptance → agent claim/delivery → in-person method recorded; order status and commission reconcile | Pending | Pending | Pending |
| Wrong role or scope refused by server; changing village does not grant access | Pending | Pending | Pending |
| English/Telugu text, wrapping, script rendering and preview disclosure | Pending | Pending | Pending |
| Loading, empty, error, retry; slow/offline/timeout then recover without duplicate orders | Pending | Pending | Pending |
| Accessible labels, 44×44 targets, keyboard/focus order, contrast and screen reader (TalkBack on Android) | Pending | Pending | Pending |

| Android evidence level | Pending fields |
|---|---|
| Built | Actions run ID / SHA / versionCode / certificate SHA-256 / actual HTTPS origin |
| Installed | Model / Android version / installed versionCode / launch result |
| Tested on device | Device alias / HTTPS backend / date / EN + TE matrix results / unresolved defects |

**Optional staff gate — Pending (owner and named operator; after HTTPS and controlled migrations):** verify key custody, private file permissions and backup; authorize the first individual out of band; bootstrap and confirm exactly once using the [staff guide](../../services/api/STAFF-ACCESS.md). Record only approval ticket, timestamp and redacted outcome. Staff access is not required for ordinary resident or Daily Needs tests.

**Pending before enabling the new administrative functions:** verify controlled migrations, pilot lifecycle on the actual HTTPS origin, independent office-contact reviewer, redacted audit scope, and a viable independent-custody succession or recovery procedure. No hosted actor or key has been provisioned by this sprint.

**Pending hosted content check:** after the approved migrations, exercise synthetic direct posting, report and scoped moderation, announcement rejection/resubmission and independent approval followed by explicit publication. Verify expiry, anonymous/signed-out boundaries and English/Telugu behavior on desktop, mobile browser and the privately signed installed APK separately. No hosted or physical evidence exists for this sprint.
