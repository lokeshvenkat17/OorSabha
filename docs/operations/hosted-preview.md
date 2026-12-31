# OorSabha hosted preview: owner’s manual

**Status: all manual work pending.** Use [the sequential checklist](hosted-preview-checklist.md) as the release record. These are instructions for the owner, not evidence that accounts, a deployment or an APK exist. Work from the same reviewed `main` commit throughout. Stop on any unexpected account, resource, charge, command failure or difference from the expected result.

## A. Confirm the release and the ₹0 boundary

One public HTTPS origin serves the resident web app at `/`, the static operations entry at `/admin/`, and ASP.NET API at `/api/v1`; the standalone Android APK calls that origin. Only named adult testers may sign in; preview sign-in does **not** verify a real phone number. Use synthetic shop/order/contact data, no real payments. Limit participation to the approved 1–3 villages within Narayanavanam and Nagari. No public registration, SMS, Firebase, critical alerts, reliable scheduled reminders, verified badges, payment gateway, store listing or production availability promise. Singapore processing requires minimal data; do not expand the pilot without privacy and legal review.

**Official documentation checked 31 December 2026 (UTC); no account or region-specific provisioning verified.** Recheck live dashboards immediately before creation and record plan, region and date, never a billing screenshot containing personal information.

| Provider | What to check | Decision at the limit |
|---|---|---|
| [Neon pricing](https://neon.com/pricing), [project creation and version availability](https://neon.com/docs/reference/api/projects/create-project), [regions](https://neon.com/docs/introduction/regions/) | Free organization, no card: 100 CU-hours/project/month (compute size × active hours), 1 GB database/project, 5 GB public transfer/project/month. Compute sleeps after 5 minutes idle. PG19 is region-dependent; require **19 + AWS Singapore** in the same creation form. | Stop before the limit or if this combination is missing; do not choose PG18, another region or paid compute. Storage is not a monthly reset. Remain text-only; a storage allowance does not authorize uploads. |
| [Render Free](https://render.com/docs/free), [regions](https://render.com/docs/regions), [Blueprint reference](https://render.com/docs/blueprint-spec) | One Free Docker web service in Singapore. Workspace shares 750 free running hours/calendar month. Sleeps after 15 minutes idle; allow about a minute to wake. Disk is ephemeral. Builds and outbound traffic consume separate included allowances. | No payment method or overages. Without a card, exhausted bandwidth/hours can suspend services; exhausted build minutes block new builds. Wait or pause. No keep-alive pings, paid disk, second service or Render Postgres (Free DB expires after 30 days). |

Provider information above is paraphrased. Confirm the owner’s personal GitHub account `lokeshvenkat17`, repo `lokeshvenkat17/OorSabha`, approved commit and successful CI (including image build and secret scan). The release assumes Render service `oorsabha-preview` and Actions artifact `oorsabha-preview-apk`. If the selected commit still declares older names in `render.yaml` or `.github/workflows/android-apk.yml`, **stop before applying or dispatching**; do not create a second service or silently select a different artifact. Other technical names, including `Villora`, stay unchanged.

## B. Prepare the Mac

Use a private zsh terminal on the owner’s Mac, password manager and encrypted backup location; turn off tracing, terminal recording, clipboard sync/history and screen sharing. Do not paste credentials into a shell command, report, issue, screenshot or `.env` file. From the approved checkout:

```zsh
cd /Users/lokeshvenkat17/Projects/Villora
pwd; git branch --show-current; git rev-parse HEAD; git status --short
xcode-select -p; dotnet --version; gh --version; gh auth status
/usr/libexec/java_home -v 17; openssl version; python3 --version
```

Check paths, clean release tree, SHA and account before proceeding. Assessment on this Mac: `brew`, `gh`, Node, pnpm, `dotnet`, `psql` and `openssl` are installed; `/usr/bin/keytool` is only a launcher and `/usr/libexec/java_home -v 17` found no JDK. Check `brew --version; node -v; pnpm -v; psql --version; gh api user --jq .login`. Only missing prerequisite: `brew install --cask temurin@17` before signing. Verify with `"$(/usr/libexec/java_home -v 17)/bin/keytool" -help`. Need Xcode command line tools (git), **.NET SDK 10** compatible with `global.json` (not runtime only), network access to NuGet, `curl` and a browser. For signing use JDK 17 `keytool` (or Android Studio’s bundled keytool); GitHub CLI for workflow/secrets. If a previously present prerequisite is unavailable, stop and consult the linked local setup guide; do not reinstall working tools. See [local setup](local-setup.md) for optional Node 24/pnpm 12.21.0 for JS checks, Android Studio/platform-tools (`adb`) for USB. No local Postgres server, Docker, Android SDK, Expo/EAS account or paid developer membership required for the hosted/Actions path. Use PG19 client tools only if doing a database backup locally. Do not install a different major to satisfy a failed check.

Build before loading hosted credentials. Use this same shell in C–E. An interrupted step is not a pass.

```zsh
set +x; umask 077
API=services/api/src/Villora.Api
dotnet restore "$API/Villora.Api.csproj" --locked-mode && dotnet build "$API" --no-restore -p:OpenApiGenerateDocuments=false
# Define only after the build succeeds; runs the operator CLI, not a local web server.
operator_cli() { dotnet run --project "$API" --no-build --no-launch-profile -- "$@"; }
```

## C. Create the Neon preview database

On neon.com select your own **Free** organization → New Project → `oorsabha-preview` (a new project label, not a database rename), AWS Asia Pacific (Singapore), PostgreSQL **19**. No extras. Check the project, branch, database and role in **Connect** before copying anything. Use **direct** connection (pooling off, no `-pooler` in host) for migration/import. Do not use a local connection, production branch or a SQL dump from production. Use the Neon SQL editor on this branch to check `SELECT current_database(), current_setting('server_version');`. Stop if it is not the selected preview database on 19.

Use Connect’s .NET/Npgsql format if offered. Otherwise copy the separate **raw** field values into a private password-manager entry with this structure (not a command): `Host=<direct host>;Port=5432;Database=<db>;Username=<role>;Password=<password>;SSL Mode=VerifyFull`. Use proper Npgsql quoting for delimiter-containing values; a `postgresql://...` URI or percent-encoded URI password is not the same format. Keep host validation enabled. Reserve migration credentials for release operations. For Render use a dedicated preview-only runtime login with needed schema usage/table DML and sequence access, without DDL or provider admin rights; verify grants on new tables after migrations. If runtime grants have not been reviewed, stop before deployment.

In private zsh, enter the **release** connection only at the hidden prompt; prevent empty input from falling back to local configuration:

```zsh
unset ConnectionStrings__Villora
read -rs 'NEON?Preview release Npgsql string (hidden): '; printf '\n'
[[ -n "$NEON" ]] && export ConnectionStrings__Villora="$NEON"
unset NEON
```

Do not proceed unless `[[ -n "$ConnectionStrings__Villora" ]]` succeeds. Do not use `printenv`, `set`, verbose DB logging or diagnostic dumps. Close the shell if unattended.

## D. Migrate and publish the reviewed geography reference

Only run the controlled CLI on the confirmed target. Before changing an existing DB, pause writes and obtain an encrypted preview-only backup and tested recovery plan; on first creation confirm the target is empty. Keep the six original LGD files on the Mac. In [importing.md → Commands](ap-geography/importing.md#commands), copy **only** the `L=...`, `R=...` and complete `INPUTS=(...)` definitions. They use absolute paths and state 28. Verify the six files exist and correspond to the reviewed acquisition. Then run each command individually and inspect its result before the next:

```zsh
operator_cli geo-import validate "${INPUTS[@]}"
operator_cli migrate
operator_cli geo-import dry-run "${INPUTS[@]}"
```

Validation must exit 0 with no blocking issues. For the documented December 10 inputs, expected fingerprint `e8a6dca6fe7418a8b96e4a9b14f61306f5e98e7a1198b5652aa28409c2bc6f9b`. Migration must succeed. Dry run rolls back: compare head and counts (1 state, 28 districts, 688 subdistricts, 17,957 villages, 14,018 local bodies, 20,175 mapping edges). Resolve differences before promoting. For a new DB only, with empty head confirmed:

```zsh
read 'FP?Reviewed validation fingerprint: '; read 'OP?Operator name: '
operator_cli geo-import promote "${INPUTS[@]}" --expect-base none --expect-fingerprint "$FP" \
  --operator "$OP" --reason 'Initial AP reference from reviewed LGD exports'
```

Record revision, base and fingerprint. For later imports use the **actual reviewed current head**, not `none`. If stale, repeat the dry run and review; never force. Identical promotion can report `already_current`. This imports AP reference data; it grants no memberships or privileges. Keep `Geography:Publication:All=false` and mandals `5400`/`5406` only. If live readback later shows more than these, do not invite testers.

### Resident access release check

Apply `20261231181821_AddResidentVillageSelection` through the same controlled `operator_cli migrate` step. It adds `community.residents` and `community.village_preferences`; no earlier migration is replaced. Before upgrading an existing database, verify the target and keep a tested private backup. On rollback revert the app to the previous compatible release; leave the additive tables intact.

Publication and resident access are separate. Production starts with **no enabled communities**. Once the owner chooses 1–3 pilot revenue villages, set `Community__ActiveVillageCodes__0` (and contiguous indices 1, 2 only if needed) to their exact LGD **village** codes in Render Environment. The service checks these against current published geography; never set `Geography__Publication__All=true`. The Development-only examples `596289` and `930510` are not a hosted activation decision. Verify `GET /api/v1/me/village` is private; after authenticated selection, switch devices and check the restored village. An unactivated village remains browsable but cannot establish resident access. Selection does not grant staff privileges.

## E. Prepare tester identities and optional Daily Needs partners

For each named tester, store one unique synthetic Indian-format number, one unique opaque subject (≤64 characters) and one unique 8–12 digit code in the owner’s vault. Use a password-manager numeric generator; reject repeats, simple sequences and reused codes. Never use an example phone, real SMS or a universal code. Generate the session hash key once: on a private Mac `openssl rand -base64 32 | tr -d '\n' | pbcopy`, paste into the vault, then `pbcopy </dev/null`. Do not show generated values in terminal output. For a generated numeric code (repeat for each, verify policy in vault):

```zsh
python3 -c 'import secrets,sys; sys.stdout.write(str(10**9+secrets.randbelow(9*10**9)))' | pbcopy
# Paste privately, then clear clipboard before doing anything else.
pbcopy </dev/null
```

For the owner’s **resident test identity** (no staff grant), and similarly for every resident, substitute only nonsecret subject aliases and synthetic display labels. Provider `preview` is essential; the default `local` cannot sign in here.

```zsh
operator_cli identity enroll --provider preview --subject owner --display-name 'Pilot resident' --operator "$OP" --reason 'Approved closed preview'
```

For an approved commerce test, use distinct subjects. These commands enroll/link the partner if needed. Check pilot coverage and agree the commission first; the examples use village 596289, mandal 5400 and 500 basis points = 5%. Never grant these roles based on village selection.

```zsh
operator_cli commerce add-seller --provider preview --subject seller-narayanavanam --display-name 'Test seller' --shop-name 'Test shop' --village 596289 --commission-bp 500 --operator "$OP" --reason 'Approved synthetic shop'
operator_cli commerce add-agent --provider preview --subject agent-narayanavanam --display-name 'Test agent' --mandal 5400 --operator "$OP" --reason 'Approved synthetic deliveries'
unset ConnectionStrings__Villora NEON
```

Unset the variables even if skipping partners or if a command fails. Match each subject exactly in F; retain internal enrollment/user IDs privately (not interchangeable). Do not give a tester GitHub, database or Render access.

## F. Deploy one Render Free service

On render.com use the owner’s personal no-card workspace, connect GitHub for **only** `lokeshvenkat17/OorSabha`. New → Blueprint → approved `main` and root `render.yaml`. Inspect the proposed change before applying: exactly one `oorsabha-preview`, Free, Docker, Singapore, root `Dockerfile`, health path `/api/v1/health/live`, manual deploy. No DB, cron, worker, disk or domain purchase. If already managed, inspect the existing Blueprint rather than creating another. The image serves `/app/webapp` and API on port 10000; do not override Docker startup or set a public browser API secret.

| Render environment key (exact) | Source |
|---|---|
| `Hosting__TrustForwardedHeaders` | Blueprint `true` (one trusted proxy hop) |
| `Identity__HostedPreview__Enabled` | Blueprint `true`; Production; leave LocalFake disabled |
| `ConnectionStrings__Villora` | Secret Npgsql TLS string for the preview runtime login |
| `Identity__TokenHashKey` | Secret stable base64 key from E; not a per-build key |
| `Identity__HostedPreview__Numbers__0__Phone` | First approved synthetic number |
| `Identity__HostedPreview__Numbers__0__Code` | Its private code |
| `Identity__HostedPreview__Numbers__0__Subject` | Matching DB subject |

Enter `sync: false` values privately in the Blueprint prompt. Under Environment add a complete Phone/Code/Subject triple for every further identity, indices 1 onward (1–50 total); apply/redeploy changes. Only owner may read settings. Do not place values in git, Docker arguments, Actions logs, `EXPO_PUBLIC_*` or `NEXT_PUBLIC_*`. Apply only after D/E pass. Record deploy ID/SHA and the actual **public HTTPS origin** shown in the service dashboard; do not guess the hostname from the service name. Never record a URL with credentials or query strings.

## G. Verify the hosted web preview before building Android

```zsh
read 'ORIGIN?Confirmed public HTTPS origin, no trailing slash or path: '
curl -fsS --max-time 90 "$ORIGIN/api/v1/health/live"
curl -fsS --max-time 90 "$ORIGIN/api/v1/health/ready"
curl -fsS --max-time 30 "$ORIGIN/api/v1/geography/states"
```

Expect `{"status":"live"}`, `{"status":"ready"}` and AP geography. Liveness only proves the process runs; readiness tests connectivity, not schema, grants or data. After a cold start wait once and retry. For persistent 503, inspect Neon usage/compute, DB target/TLS and Render secret names. For startup failure check provider conflict, missing key, invalid triples; never copy raw logs or env values into tickets. For empty villages check revision and publication settings before changing anything.

Open `/` on desktop and a mobile browser. Choose a published village, verify both pilot mandals are reachable and no other mandal is offered. More → Sign in (preview): check no-real-phone notice, sign in with privately supplied credentials, refresh, sign out, confirm protected actions stop. Try one unconfigured synthetic identity: generic response, no access. Signed-in resident must not enter seller/delivery functions as a partner. Do not repeatedly guess codes: per number 1 start/min, 3/hour, 5 wrong then 15-minute cooldown, 10 wrong/UTC day; defaults across preview 200 starts/60 wrong per UTC day. Counters are in memory; do not restart to bypass limits. For a denied known tester check issuer, subject, enrollment and disabled state privately. Apply the I matrix separately on both browsers.

## H. Sign and build the hosted Android APK

Use the existing private release key and encrypted backup if either exists. Never replace a key merely because a password is missing. Only if this is the first signing setup, in private zsh:

```zsh
umask 077
KEY="$HOME/oorsabha-keys/oorsabha-release.jks"
mkdir -p "$HOME/oorsabha-keys"
# Only on confirmed first creation; do not overwrite a key.
[[ ! -e "$KEY" ]] && "$(/usr/libexec/java_home -v 17)/bin/keytool" -genkeypair -v -storetype JKS -keystore "$KEY" -alias oorsabha -keyalg RSA -keysize 4096 -validity 10000 -dname 'CN=OorSabha preview, O=OorSabha, C=IN'
```

Use password prompts; back up keystore, alias and passwords outside the repo, encrypted and recoverable. Record the expected public certificate SHA-256 using `keytool -list -v -keystore "$KEY" -alias oorsabha`. Use the same key for updates. Populate repository Actions secrets directly (macOS `base64 -i`, no plaintext/base64 file):

```zsh
REPO=lokeshvenkat17/OorSabha
base64 -i "$KEY" | gh secret set ANDROID_RELEASE_KEYSTORE_BASE64 -R "$REPO"
gh secret set ANDROID_RELEASE_STORE_PASSWORD -R "$REPO"
gh secret set ANDROID_RELEASE_KEY_PASSWORD -R "$REPO"
gh secret set ANDROID_RELEASE_KEY_ALIAS -R "$REPO" --body oorsabha
```

Enter passwords at the private prompts, not with `--body`. Use only the verified **public HTTPS origin** from G, not `/api/v1`, localhost, LAN HTTP, a token or a signed URL. Confirm `main` is still the tested SHA and included Actions minutes are available. Actions → Android preview APK (manual) → Run workflow, `allow_debug_signing=false`, or:

```zsh
gh workflow run android-apk.yml -R "$REPO" --ref main -f api_base_url="$ORIGIN" -f allow_debug_signing=false
```

Watch that run. Require a successful release build and matching certificate fingerprint. Record run ID, commit, `versionCode` (workflow run **number**, not run ID), cert SHA-256 and origin. Download `oorsabha-preview-apk` from that run within **3 days** and unzip `app-release.apk`. Never distribute a debug fallback or a mismatched certificate. Missing secret → correct it privately and run again, not with debug enabled.

Before transfer, `apkanalyzer manifest application-id app-release.apk` must print `io.github.lokeshvenkat17.oorsabha`. Record it with the build evidence. The old `.villora` package is a separate install; leave it and its data intact. Start the new app by its icon and sign in again.

## I. Install, test and decide whether to invite testers

Transfer the signed APK privately to a named tester (USB preferred). Allow “Install unknown apps” only for the transfer app, open the APK, then turn that permission off. With authorized USB debugging, optional: `adb devices`, `adb install -r /path/to/app-release.apk`, then `adb shell dumpsys package io.github.lokeshvenkat17.oorsabha | grep -E 'versionCode|versionName'`. Disable USB debugging afterward. Open with Metro stopped: no dev launcher. Record model, Android version and launch result **separately from build evidence**. On signature mismatch stop and check the certificate; removing an old debug build erases local data and requires the device owner’s approval. For downgrades use a newer signed build, not a forced install.

Use the matrix in [checklist.md](hosted-preview-checklist.md) with a separate result per client. Repeat in English and Telugu. Check selected village, preview notice, sign-in, reload/relaunch, sign-out, Home community content alongside Daily Needs, navigation and wrong-role refusal. A chosen village never proves residence or grants a role. Test server refusals through normal UI or a reviewed read-only endpoint (e.g. signed out `/api/v1/seller/me` → 401; signed-in non-seller → 403). Do not collect tokens as evidence.

For a commerce pilot use separate sessions for each actor. Seller → add an available synthetic product; customer → Home → Daily Needs → request, synthetic delivery details only; seller → accept; matching mandal agent → claim and mark delivered, recording simulated cash or UPI collected **in person**. Customer checks final status. Check duplicate prevention after a slow response; inspect order history before retrying. Exercise cancellation/rejection on separate synthetic orders. From a new private operator shell with C’s DB setup, `operator_cli commerce report --since YYYY-MM-DD --until YYYY-MM-DD` for a UTC range covering the delivery; compare delivered count, sales and agreed commission. Unset the DB string afterward. No real money or payment identifiers. If partners were skipped, commerce E2E is **untested**, not passed.

Record failures and block rollout for missing parity, wrong-scope access, missing preview notice or inconsistent payment/order state. Only after gates pass share the origin, release APK and each tester’s own credential privately (separate from release evidence). Never share a master list. Do not treat desktop screenshots, historical CI runs or emulator tests as proof of a device test.

## J. Operate, revoke and recover

- Before each release check quotas and last known good SHA; leave auto-deploy off. At 80% of any included allowance pause optional builds/imports/tests and review usage; stop affected capability before exhausting it. Follow provider notices, no upgrade or keep-alives. Preserve text-only operation and no dependable alerts/reminders.
- For a new commit review migrations, secure backup and restore path first, run the CLI migration once against the confirmed preview DB, then manually deploy that same SHA, repeat G–I. Test a matching-signed APK update over the prior release. A compatible previous image may be redeployed only after confirming it can read the current schema. Otherwise pause and fix forward; never automatically downgrade schema or restore over newer user writes. For geography rollback, dry-run the earlier reviewed sources, then promote them against the current revision with approval and reason.
- Offboarding: confirm target privately. For a created user run `operator_cli identity disable --user "$USER_ID" --operator "$OP" --reason 'Preview access withdrawn'` against the preview DB. Use the **user** UUID, not enrollment UUID. This revokes sessions. Remove their full triple from Render, keep remaining indices contiguous, redeploy, ensure existing session and new sign-in both fail. For an enrollment never used, remove the config before any sign-in; do not recycle its subject. Close the operator shell after unsetting credentials.
- Suspected disclosure: suspend preview access while investigating, disable affected accounts and revoke sessions. Replace exposed codes and affected DB credentials in the vault and Render. Rotating `Identity__TokenHashKey` invalidates **everyone’s** sessions; coordinate and re-test. If a signing key leaks, stop distributing and plan a verified reinstallation; do not silently swap keys. Use only timestamp, scope, trace/correlation ID, deploy/run ID, error code and redacted outcome for support. Never copy credentials, private contact details, request bodies or logs wholesale.
- If ending the pilot, stop invitations, revoke accounts and suspend the service first. Agree retention, backup expiry and deletion with the owner before any irreversible cleanup. No database deletion as a troubleshooting step.

**Implementation references** (relative to `docs/operations`): [Blueprint](../../render.yaml), [image](../../Dockerfile), [CI](../../.github/workflows/ci.yml), [APK workflow](../../.github/workflows/android-apk.yml), [operator commands](../../services/api/src/Villora.Api/Persistence/), [health checks](../../services/api/src/Villora.Api/Health/HealthEndpoints.cs), [preview identity policy](../phase-0/adr/0010-hosted-preview-test-numbers.md), [geography release](ap-geography/importing.md), [Android evidence policy](../../.kiro/steering/cross-platform.md).

### Operator handoff

A–G are mandatory for hosting; partner enrollment is optional unless testing orders. H–I are mandatory for claiming Android readiness. J applies to updates. The owner handles account authorization, CAPTCHAs, vault entries, signing key and device. Kiro can prepare commands, inspect redacted errors and verify public endpoints only on request. Return only checklist ID, outcome and safe evidence (version, public origin, build SHA, run ID or public certificate fingerprint). Never send a secret or screenshot of a secret setting. On CI failure open the run → failed job → first failed step; report the step and redacted error, not an entire log. A failing image job blocks deployment even when web and backend tests pass.

The image includes the Next.js static export under `/admin/`. After deployment open that address, check the session status, and confirm that a resident session exposes no administrative records or commands. Staff login requires the separate operator bootstrap below; village role management is not enabled by signing in as a resident.

### Staff access (optional, separate release gate)

Leave `Staff__Origin` and `Staff__KeyFile` unset until staff operations are needed. The three additive migrations `AddFirstPlatformStaff`, `VillageAdminAssignments` and `VillageStaffWorkspace` create no default staff user or grant. See [first platform staff assignment](../../services/api/STAFF-ACCESS.md) for owner-authorized provisioning, confirmation, key custody, named recovery and revocation. Never put a seed, enrollment file or private key in a Blueprint, image, Actions artifact or chat. A hosted launch requires a private key mount readable by the non-root process with the documented Unix permissions. If the free host cannot provide it, leave staff login disabled; do not loosen file permissions or enable paid storage. Validate sign-in, CSRF, replay, audit and revocation on the HTTPS origin before granting operational access.

### Community availability, institutional directory and audit

Run `migrate` as a controlled release after backup and target verification; this adds `ReviewedInstitutionalContacts` and `CommunityLifecycle`. Do not change official LGD codes or copy the development activation settings to hosting. The configured maximum of three active village codes remains the outer limit. For compatibility a listed village with no override is active-public: configure **only** codes approved for immediate publication; leave the list empty otherwise. Under `/admin/` → Platform Admin → Manage communities, review the effect, enter a reason and confirm. Suspended or draft communities do not accept protected community writes. Reactivate to active-unpublished, then explicitly publish; existing grants and authored data survive. The LGD picker and delivery scope are separate. Verify suspension with a second browser session, followed by an independently checked permit/deny decision, before admitting testers.

Village Admins may prepare corrections to institutional office contacts; an independent assigned admin must verify the cited source and exact office line before publication. If there is no second reviewer, leave the draft unpublished. No private or real contact details belong in release evidence. Before staff release also review [succession and key-custody constraints](platform-succession.md); a sole maintainer must not act as both signers.

### Text community and ordinary announcement release

Also expect `CommunityTextParticipation`, `CommunityTextEditTime` and `OrdinaryAnnouncements` in the reviewed migration chain. New tables contain no posts, notices or reports by default. Review runtime grants on the new module-owned tables before admitting testers. With synthetic accounts in an enabled community, verify that a post appears directly, a submitted announcement stays private after approval, and only a separate publication exposes it inside its display window. Check report handling from a different assigned Village Admin and absence of its private data from public reads. Do not enable image uploads, emergency alerts, chat or event submissions on the strength of these tests.
