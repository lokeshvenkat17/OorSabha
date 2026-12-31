# OorSabha brand inventory and compatibility decisions

Product Owner decision, 31 December 2026: **OorSabha** replaces Villora in display text, in both languages. Use temporary neutral artwork only. This inventory records the pre-rename baseline, not current line numbers. The repository and Android package migrations below are **not authorized**.

| Classification | Disposition in this release |
|---|---|
| Safe immediately | Display text, attribution, API documentation metadata, text branding and neutral placeholder assets. New (never provisioned) Render service `oorsabha-preview`, CI image tag and future artifact `oorsabha-preview-apk`. No host is being moved. |
| Coordinated migration | Private npm scope, .NET namespaces/assemblies, OpenAPI filename and build variables: preserve until all consumers and lockfiles can move atomically. GitHub slug and Android application ID need separate owner decisions. |
| Temporary compatibility | Keep database name, CLI connection key, Compose volumes, scheme, cookie names and paths, secure-store and local keys, identity issuers, proof/session identifiers and user-secrets store. No credential rotation or account relinking. |
| Historical or immutable | Keep accepted ADR rationale, migration files and IDs, previous release evidence, exact repository links, upstream LGD codes and provenance and secret-scan history. Historical mentions describe the former name. |

## Implementation map

| Family | Where to change / what to preserve |
|---|---|
| Resident strings | `apps/mobile/src/i18n/locales/{en,te}.json`: 9 values per language, at 3, 30, 36, 208, 221–222, 254, 343, 361. App name, accessible logo label, welcome, More/About, intro, unreachable server, seller registration, commission. Both use the Latin brand today. Use a semantic name value and interpolation in sentences, with Telugu review for inflection; preserve interpolation of the commission percentage. Check `apps/mobile/__tests__/i18n.test.ts:21` if the approved scripts differ. `apps/mobile/app/welcome.tsx:47–49`, `app/+not-found.tsx:25`, `app/_layout.tsx:33`, `src/components/Header.tsx:15–22,95–99` under `apps/mobile` consume name/art indirectly. |
| Native/web display and admin | `apps/mobile/app.config.ts:23–32,44–61,66–79`: launcher label, web name/shortName/description, icon, adaptive icon, favicon and splash. Keep the Preview disclosure. `apps/admin/app/layout.tsx:5` (browser title) and `apps/admin/app/page.tsx:8` (heading) are separate sites. `apps/mobile/metro.config.js:39` shows a branded error; `apps/mobile/scripts/serve-spa.mjs` has operator copy. `apps/mobile/scripts/smoke/connected-flow.mjs:146` asserts literal commission copy. |
| Artwork (zero literal hits required) | The mark is two cream V strokes and an orange sun, also drawn in green on the splash. Change the drawing in `apps/mobile/scripts/generate-brand-assets.py:45–59,92–101` before regenerating `apps/mobile/assets/images/{icon.png,adaptive-icon.png,splash-icon.png,favicon.png}` (1024², 1024², 512², 64² RGBA respectively). Review small sizes, adaptive mask/safe zone, splash and contrast; changing text or filenames alone leaves the V. `apps/mobile/src/theme/tokens.ts` and Expo palette are design inputs, not automatically subject to replacement. |
| Packages/tooling | Root private `villora`; four `@villora/{mobile,admin,api-client,tooling}` manifests. Coordinate any scope move with imports, CLI filters, root scripts, Docker stages, CI, admin/mobile tsconfig references where present, docs and `pnpm-lock.yaml` (regenerate via pnpm then frozen install). No registry publication required. `apps/mobile/src/api/villora.ts` is authored; rename imports atomically if moving it. Temp directories for browser/smoke and synthetic tests can change without migrating real data. |
| API contract and client | `services/api/src/Villora.Api/Program.cs:54,97` and `Identity/AuthEndpoints.cs:72` under that project produce the 3 descriptions/title in `contracts/openapi/villora-v1.json:4,729,2828`. Change producers first; `Villora.Api.csproj:8` controls output basename. Rebuild solution, review contract, then `pnpm gen:api-client`; `packages/api-client/package.json:9` configures ignored `src/generated/schema.d.ts`; `packages/api-client/src/index.ts` exports `createVilloraClient`. Coordinate exports/imports or alias temporarily. Preserve `/api/v1`, operation contracts and stable error codes. If moving contract, patch `.github/workflows/ci.yml:55–77` to read **old path on base** and new path on head (then prefer new with fallback); a skipped breaking check isn't a pass. Spec-only `urn:villora:problem:*` examples are not evidence of a live URI change. |
| .NET solution, projects, locks | `services/api/Villora.slnx`, API, 13 module projects, shared kernel, 3 test projects: 18 csproj. Path, filename, default assembly/root namespace, imports, `ProjectReference`, solution entries, test discovery/allowlists and `packages.lock.json` are coupled. If internal rename approved, use one mechanical change, regenerate affected NuGet locks, verify locked restore and run architecture, unit and PostgreSQL integration tests; update Docker DLL entrypoint and all CLI/CI references. Do not mix namespace changes with schema changes. |
| EF and durable data | `services/api/src/Villora.Api/Persistence/` contains `VilloraDbContext.cs`, three existing migrations, their designers, and `Migrations/VilloraDbContextModelSnapshot.cs`. CLR model strings in generated metadata are extensive. Preserve migration IDs, history table, physical schemas/tables and data. If renaming namespaces, reconcile snapshot/designer references; inspect pending-model changes and SQL, test from existing and empty synthetic DB. No drop/recreate, reset or replay of applied migrations. |
| Sessions, browser and native storage | `Identity/IdentitySetup.cs:218,267–268` under the API: `villora_csrf`, `villora_access`, `villora_refresh`. `Identity/TestNumberSignIn.cs:65–66`: `urn:villora:local-fake`, `urn:villora:hosted-preview`; issuer + subject links accounts/enrollments. Keep even for a new UI label; a naive replacement can orphan accounts. Keep `apps/mobile/src/api/nativeSession.ts:9` (`villora.session.refresh`) and `apps/mobile/src/state/storage.ts:5` (`villora.demo.v1`). If later mandated: design/test bounded old-key read and new-key write within the same sandbox, logout/expiry cleanup of both, fail closed on ambiguous credentials, or explicitly approve sign-out/reset. Never copy tokens across app IDs/origins. Preserve CSRF protections; update cookie smoke regex at `apps/mobile/scripts/smoke/sign-in-flow.mjs:79` so tests cannot pass on an obsolete prefix. |
| Infra, secrets and telemetry | `infra/compose/compose.yaml`: `villora-dev`, role/DB `villora`, `villora-postgres19-data`, healthcheck. Renaming the project/volume can select an empty volume; keep physical names. `Persistence/PersistenceSetup.cs:8`, appsettings, CLI commands, design-time factory, tests and `render.yaml:20` use the connection setting; `Villora.Api.csproj:4` selects user-secrets store `villora-api-dev`. Keep names or provision aliases privately before switching. No rotation, secret dumps, database rename or volume deletion. `render.yaml:6` names `villora-preview`; `Dockerfile` and CI select filters, project paths, DLL and image tag. For any already provisioned service, keep service and URL stable: new origin loses browser cookies/storage and old APKs have compiled API URLs. Verify provider linking separately; no new service, paid resource or domain. `HttpPipelineMiddleware.cs`, `CorrelationId.cs`, `CorsSetup.cs` and `RedactingJsonConsoleFormatter.cs` carry log categories, span tag, formatter and internal policy/item names: coordinate dashboards/config without relaxing CORS/redaction. |
| Build variables and credentials | `VILLORA_API_PROXY`, `VILLORA_BUILD_PROFILE`, `VILLORA_VERSION_CODE`, `VILLORA_TEST_POSTGRES` and `VILLORA_RELEASE_{STORE_FILE,STORE_PASSWORD,KEY_ALIAS,KEY_PASSWORD}` have producers and consumers across app config, Expo profiles, plugin, tests, workflows and docs. Preserve or switch together with temporary compatibility. `ANDROID_RELEASE_*` Actions secret **names** are already brand-neutral. Keystore paths/alias and certificate subject in historical instructions can contain the old name: never generate a replacement key just for branding. |
| Docs, history and governance | Update current README, operational commands/paths, phase-0 narrative, steering and active specs; exact hits below. `.kiro/specs/villora-foundation/` has 3 files; if moved, fix inbound references. Preserve attribution, quoted decisions, dates, previous run evidence and audit trail; add a dated supersession/old→new mapping rather than falsifying history. `.gitleaksignore:6` pins a historical commit/path fingerprint: preserve it, do not broaden exclusions. ADR 0006 separates display and build identity. Historical alias `GramaSetu` has 2 additional references (`.kiro/specs/villora-foundation/requirements.md:43`, `docs/phase-0/adr/0006-configurable-brand-boundary.md:19`); these describe a prohibition, not live UI. Keep LGD source/provenance and third-party names intact. |

## GitHub rename runbook — future owner action only

1. Obtain repo-admin approval for **lokeshvenkat17/Villora → lokeshvenkat17/OorSabha** and exact case. Confirm target availability in the account, source repo ID, default branch, attached Render project, automations/webhooks, branch rules, Pages/Actions consumers and current origin. Record names/settings, not secret values. Coordinate with owners of the dirty working tree; do not stash/reset or push their changes. No transfer, recreation or history rewrite.
2. In the existing GitHub repository → **Settings → General → Repository name → `OorSabha` → Rename**. Stop on different owner, existing target, inadequate access or an unexpected external integration. This does not rename local folders or change Android IDs.
3. For each HTTPS clone after verifying the old origin: `git remote set-url origin https://github.com/lokeshvenkat17/OorSabha.git`; for an existing SSH clone retain SSH: `git remote set-url origin git@github.com:lokeshvenkat17/OorSabha.git`. Verify `git remote -v`, `git ls-remote --exit-code origin refs/heads/main`, and `gh repo view lokeshvenkat17/OorSabha --json id,nameWithOwner,defaultBranchRef` against the recorded ID/branch. Local directory move is optional and separately approved; update IDE/worktrees and absolute path docs if done.
4. Update clone links, `gh ... -R` examples, badges, external workflow callers, Pages URLs (if used), GitHub App allowlists and Render source binding; verify branch protections, required checks, Actions permissions, environment/secret availability **by name**, webhook deliveries and a PR CI run. Verify the existing free service still points to the same repo and branch with auto-deploy off. Separate approval for a deploy or build distribution. Ordinary web and Git remotes redirect, but project Pages URLs and repository-hosted Actions are exceptions. Do not reuse the old name. If validation fails, pause; rollback rename only after admin approval and availability check, restore clone/remotes and bindings, verify same ID. [GitHub rename documentation](https://docs.github.com/en/repositories/creating-and-managing-repositories/renaming-a-repository).

## Android rename runbook — select one path before building

1. Record actual last distributed APK's applicationId, versionCode, certificate SHA-256 and signing kind (debug/private), API origin and installed tester baseline if available. Existing run evidence in `docs/operations/android-apk.md` is not on-device proof. Display spelling is approved; preserve the current signing identity and link compatibility. If signer is unknown, stop; never print key material.
2. **Recommended: update in place.** Change `name` and artwork/web fields in `apps/mobile/app.config.ts`; keep `android.package = io.github.lokeshvenkat17.villora`, same cert, storage keys and existing `villora` link scheme. Keep Expo slug unless project/development-link impact has been reviewed (`exp+villora` exists in the local manifest). Add/test an approved new scheme alongside the old one only if needed. Do not change iOS bundle ID indirectly via shared `APPLICATION_ID`.
3. **Alternative: new app, requires separate written approval.** Split Android package from shared iOS constant; set `android.package` to approved ID (candidate `io.github.lokeshvenkat17.oorsabha`); decide slug/scheme intentionally. With both apps installed avoid competing handlers for the same scheme. New package is a separate install even with the same certificate: private data, SecureStore and preferences do not transfer. Inform named testers, install side by side, select village and sign in anew, verify server-backed account/orders; sign out/revoke obsolete device sessions before retiring old app. No automatic uninstall; it erases local data and requires tester consent. Same ID with different cert also cannot update; explicitly gate any fresh install of that kind. No Play release, iOS move or push-provider migration. [Android application ID](https://developer.android.com/build/configure-app-module).
4. Update generator and rebuild the 4 images. In a clean disposable checkout (prebuild uses `--clean`), `pnpm install --frozen-lockfile && pnpm gen:api-client`; use `pnpm --filter @villora/mobile run apk:prebuild` then `apk:build` under the same filter with signing vars provided privately, or run `.github/workflows/android-apk.yml`: `gh workflow run android-apk.yml -R lokeshvenkat17/OorSabha --ref main -f api_base_url="$APPROVED_HTTPS_PREVIEW_ORIGIN" -f allow_debug_signing=false` **after** GitHub rename and release approval. Use new package filter only if actually changed. Ensure workflow run number / `VILLORA_VERSION_CODE` exceeds last distributed version for in-place update. Never edit ignored native sources or fall back to shared debug key for a tester release.
5. Retrieve successful run's artifact (`villora-preview-apk` today; rename workflow label and operator docs together). From SDK tools verify `apkanalyzer manifest application-id "$APK"`, `apkanalyzer manifest version-code "$APK"`, `apkanalyzer manifest permissions "$APK"`, `apksigner verify --print-certs "$APK"`; compare ID, version, permissions and SHA-256 to expected baseline. On approved device: `adb install -r "$APK"` for same-ID update or `adb install "$APK"` for new ID. Check launcher label, mask/splash, deep links, session continuity or intended re-auth, sign-out, EN/Telugu layout, TalkBack, preview disclaimer and API-backed flows. Verify desktop/mobile web in both languages as distinct checks. Record **built** (run/versionCode/cert), **installed** (model/OS) and **tested** (flows/origin) separately. Failure: withhold distribution; fix forward with higher versionCode and original signer for in-place update, or retain working old app for side-by-side rollout. No downgrade, forced reset or uninstall as rollback.

## Acceptance and exclusions

Owner gates: approved display/design and Telugu review → independent decisions on GitHub slug, internal namespaces, installed identity and persistence → reviewed PR and contract/lock/generated-output checks → explicit release/deploy/tester approval. Require `dotnet` build/test, locked restores, OpenAPI drift/breaking diff, `pnpm` frozen install, lint/typecheck/tests, admin build, Expo web export and smoke, Docker preview health and Android evidence appropriate to the chosen scope. Re-scan source, paths, exported titles/favicon and final APK. Record each permitted residual literal with owner/reason (historical or stable technical ID). A zero-string policy would break continuity. No live provider state, name availability, legal clearance, installed APK, credentials or external client dependencies verified here.

## Reproducible inventory: working tree, not just HEAD

`main` at `f34df40`, with existing staged/unstaged work. Union of `git ls-files -z` (310) and `git ls-files -o --exclude-standard -z` (10 nonignored untracked files). Count case-insensitive non-overlapping substring `villora` in each UTF-8 text file (including locks regardless of diff attributes); count relative paths independently, including parent directory matches. PNGs counted as assets, not text. No Git history, dependency caches, local evidence/secret stores or provider resources in source totals.

|Family|Files scanned|Content-positive files|Matching lines|Occurrences|Matching paths|
|---|---:|---:|---:|---:|---:|
|.NET solution, project and test sources|108|104|421|481|104|
|API contract and guide|2|2|4|5|1|
|Admin|6|3|3|3|0|
|Decision records|11|7|19|23|0|
|EF migration history/metadata|7|7|244|244|7|
|Expo app, tools and tests|85|26|62|65|1|
|GitHub automation|3|2|23|24|0|
|Local infrastructure|3|1|6|7|0|
|NuGet lockfiles|18|17|166|166|18|
|Operator guides and operational evidence|13|9|83|101|0|
|Phase-0 planning|11|8|46|49|0|
|Resident locale values|2|2|18|18|0|
|Root, Docker/Render and orchestration|17|8|26|29|0|
|Source artwork|4|0|0|0|0|
|Specs / andhra-geography-village-governance|7|6|17|21|0|
|Specs / daily-needs-orders|3|2|4|6|0|
|Specs / platform-foundation|3|3|17|19|0|
|Specs / resident-web-demo|3|3|5|5|0|
|Specs / villora-foundation|3|3|6|6|3|
|Steering|6|6|11|11|0|
|Workspace libraries and codegen|5|3|5|6|0|
|**Total**|320|222|1186|1289|134|

19 distinct branded directory basenames (full directories listed below); 23 file paths have a branded **basename**. Other matching file paths inherit a branded directory. Checkout directory `Villora` is separate; do not count it once per file.

`.kiro/specs/villora-foundation`; `services/api/src/Villora.Api`; `services/api/src/Villora.Modules.Administration`; `services/api/src/Villora.Modules.Announcements`; `services/api/src/Villora.Modules.Audit`; `services/api/src/Villora.Modules.Commerce`; `services/api/src/Villora.Modules.Community`; `services/api/src/Villora.Modules.Directory`; `services/api/src/Villora.Modules.Events`; `services/api/src/Villora.Modules.Geography`; `services/api/src/Villora.Modules.Identity`; `services/api/src/Villora.Modules.Media`; `services/api/src/Villora.Modules.Moderation`; `services/api/src/Villora.Modules.Notifications`; `services/api/src/Villora.Modules.Trust`; `services/api/src/Villora.SharedKernel`; `services/api/tests/Villora.ArchitectureTests`; `services/api/tests/Villora.IntegrationTests`; `services/api/tests/Villora.UnitTests`.

### Derived output observed locally (separate from source totals; rebuild, do not edit)

|Tree|Files present|Matching relative file paths¹|Files with literal²|Occurrences²|
|---|---:|---:|---:|---:|
|`apps/mobile/android`|44|2|6|19|
|`apps/mobile/dist`|69|0|5|31|
|`apps/mobile/.expo`|24|0|0|0|
|`apps/admin/out`|21|0|10|19|
|`apps/admin/.next`|169|0|10|21|
|`packages/api-client/src/generated`|1|0|1|2|
|`services/api/**/{bin,obj}`|2470|2470|247|10090|

¹ From repository root. ² Selected build text formats (TS/JS incl. source maps, HTML/CSS, XML, JSON, Gradle, Kotlin, Java, C#, props/targets/config/properties, txt); binaries not searched. Counts are local and may be stale. `apps/mobile/android/settings.gradle:34`, `app/build.gradle:90–92`, `app/src/main/AndroidManifest.xml:30–31`, `app/src/main/res/values/strings.xml:2`, and `app/src/main/java/io/github/lokeshvenkat17/villora/` (last four relative to Android root) are generated projections. Five splash density PNGs, 15 launcher WebPs and 2 adaptive launcher XMLs under `app/src/main/res/`. Web export produces `apps/mobile/dist/{index.html,404.html,favicon.ico,assets/}`; admin `out/` and `.next/` need a rebuild. Ignored `packages/api-client/src/generated/schema.d.ts:206,785` contains two copied doc comments. Do not rewrite `node_modules`, `.git`, `.local/lgd`, device files or published artifacts.

### Source locator: one row per matching file or source image

Path = match in full relative path. Counts are literal occurrences, not line counts. Line numbers refer to the working copy; ranges denote consecutive matching lines. A dash means no content hit.

#### .NET solution, project and test sources

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`services/api/README.md`|—|10|1, 6–8, 11, 13, 15, 17|
|`services/api/Villora.slnx`|yes|36|3–17, 20–22|
|`services/api/src/Villora.Api/Commerce/CommerceEndpoints.cs`|yes|28|2–8, 10, 91, 104, 118, 163, 170, 183, 194, 208, 214, 221, 241, 264, 271, 279, 298, 312, 318, 324, 331, 339|
|`services/api/src/Villora.Api/Geography/GeographyEndpoints.cs`|yes|12|3–5, 7, 92, 105, 118, 131, 145, 169, 183, 199|
|`services/api/src/Villora.Api/Geography/GeographyPublication.cs`|yes|2|1, 3|
|`services/api/src/Villora.Api/Health/HealthEndpoints.cs`|yes|3|2, 4, 46|
|`services/api/src/Villora.Api/Hosting/CorrelationId.cs`|yes|2|3, 8|
|`services/api/src/Villora.Api/Hosting/CorsSetup.cs`|yes|4|3, 7, 17, 39|
|`services/api/src/Villora.Api/Hosting/HttpPipelineMiddleware.cs`|yes|6|2, 4, 16, 18, 54, 69|
|`services/api/src/Villora.Api/Hosting/Paging.cs`|yes|2|4, 6|
|`services/api/src/Villora.Api/Hosting/ProblemDetailsSetup.cs`|yes|2|1, 9|
|`services/api/src/Villora.Api/Hosting/RateLimitingSetup.cs`|yes|2|5, 26|
|`services/api/src/Villora.Api/Hosting/RequestLanguage.cs`|yes|1|1|
|`services/api/src/Villora.Api/Hosting/WebApp.cs`|yes|2|5, 85|
|`services/api/src/Villora.Api/Identity/AuthEndpoints.cs`|yes|15|4–7, 9, 72, 177, 190, 209, 224, 237, 260, 274, 302, 354|
|`services/api/src/Villora.Api/Identity/IdentitySetup.cs`|yes|8|3–5, 7, 26, 218, 267–268|
|`services/api/src/Villora.Api/Identity/TestNumberSignIn.cs`|yes|3|5, 65–66|
|`services/api/src/Villora.Api/Logging/ApiLog.cs`|yes|1|1|
|`services/api/src/Villora.Api/Logging/LoggingSetup.cs`|yes|2|3, 7|
|`services/api/src/Villora.Api/Logging/RedactingJsonConsoleFormatter.cs`|yes|2|5, 13|
|`services/api/src/Villora.Api/Logging/SensitiveDataRedactor.cs`|yes|1|3|
|`services/api/src/Villora.Api/Persistence/CommerceCommand.cs`|yes|14|3–9, 11, 61–62, 67, 73, 178|
|`services/api/src/Villora.Api/Persistence/DesignTimeDbContextFactory.cs`|yes|9|4, 7, 10, 12, 15–16, 18, 21, 23|
|`services/api/src/Villora.Api/Persistence/GeographyImportCommand.cs`|yes|12|6–8, 10, 15–17, 126–127, 130, 136|
|`services/api/src/Villora.Api/Persistence/IdentityCommand.cs`|yes|12|2–5, 7, 13–14, 65–66, 71, 77|
|`services/api/src/Villora.Api/Persistence/MigrationCommand.cs`|yes|9|4, 6, 9, 19–20, 25, 30, 34|
|`services/api/src/Villora.Api/Persistence/ModuleCatalog.cs`|yes|14|2–14, 16|
|`services/api/src/Villora.Api/Persistence/PersistenceSetup.cs`|yes|5|4, 8, 17, 19, 30|
|`services/api/src/Villora.Api/Persistence/VilloraDbContext.cs`|yes|3|3, 9|
|`services/api/src/Villora.Api/Program.cs`|yes|21|1–7, 32, 40–43, 47–48, 54, 63, 66–68, 86, 97|
|`services/api/src/Villora.Api/Properties/launchSettings.json`|yes|1|4|
|`services/api/src/Villora.Api/Villora.Api.csproj`|yes|30|4, 8, 25–38|
|`services/api/src/Villora.Api/appsettings.Development.json`|yes|0|—|
|`services/api/src/Villora.Api/appsettings.json`|yes|1|11|
|`services/api/src/Villora.Modules.Administration/AdministrationModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Administration/Villora.Modules.Administration.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Announcements/AnnouncementsModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Announcements/Villora.Modules.Announcements.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Audit/AuditModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Audit/Domain/SecurityEvent.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Audit/Infrastructure/AuditModelConfiguration.cs`|yes|2|3, 5|
|`services/api/src/Villora.Modules.Audit/Villora.Modules.Audit.csproj`|yes|5|3, 7, 11–12|
|`services/api/src/Villora.Modules.Commerce/Application/CommerceService.cs`|yes|2|2, 4|
|`services/api/src/Villora.Modules.Commerce/CommerceModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Commerce/Domain/CommerceEntities.cs`|yes|2|1, 18|
|`services/api/src/Villora.Modules.Commerce/Infrastructure/CommerceModelConfiguration.cs`|yes|2|3, 5|
|`services/api/src/Villora.Modules.Commerce/Villora.Modules.Commerce.csproj`|yes|5|3, 7, 11–12|
|`services/api/src/Villora.Modules.Community/CommunityModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Community/Villora.Modules.Community.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Directory/DirectoryModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Directory/Villora.Modules.Directory.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Events/EventsModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Events/Villora.Modules.Events.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Geography/Domain/ImportRecords.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Geography/Domain/ReferenceEntities.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Geography/GeographyModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Geography/Import/LgdReaders.cs`|yes|1|5|
|`services/api/src/Villora.Modules.Geography/Import/LgdSnapshot.cs`|yes|1|6|
|`services/api/src/Villora.Modules.Geography/Import/ReferencePromoter.cs`|yes|2|3, 5|
|`services/api/src/Villora.Modules.Geography/Import/ScriptDetector.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Geography/Infrastructure/GeographyModelConfiguration.cs`|yes|2|3, 5|
|`services/api/src/Villora.Modules.Geography/Reading/DisplayNames.cs`|yes|1|4|
|`services/api/src/Villora.Modules.Geography/Reading/GeographyReadModels.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Geography/Reading/GeographyReader.cs`|yes|3|2, 4, 27|
|`services/api/src/Villora.Modules.Geography/Reading/PublicationScope.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Geography/Villora.Modules.Geography.csproj`|yes|5|3, 7, 11–12|
|`services/api/src/Villora.Modules.Identity/Application/SessionService.cs`|yes|2|4, 6|
|`services/api/src/Villora.Modules.Identity/Domain/IdentityEntities.cs`|yes|3|1, 9, 36|
|`services/api/src/Villora.Modules.Identity/IdentityModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Identity/Infrastructure/IdentityModelConfiguration.cs`|yes|2|3, 5|
|`services/api/src/Villora.Modules.Identity/Villora.Modules.Identity.csproj`|yes|5|3, 7, 11–12|
|`services/api/src/Villora.Modules.Media/MediaModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Media/Villora.Modules.Media.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Moderation/ModerationModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Moderation/Villora.Modules.Moderation.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Notifications/NotificationsModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Notifications/Villora.Modules.Notifications.csproj`|yes|2|3|
|`services/api/src/Villora.Modules.Trust/TrustModule.cs`|yes|1|1|
|`services/api/src/Villora.Modules.Trust/Villora.Modules.Trust.csproj`|yes|2|3|
|`services/api/src/Villora.SharedKernel/Results/DomainError.cs`|yes|1|1|
|`services/api/src/Villora.SharedKernel/Villora.SharedKernel.csproj`|yes|0|—|
|`services/api/tests/Shared/SyntheticLgd.cs`|—|3|4, 6, 70|
|`services/api/tests/Villora.ArchitectureTests/ClientIsolationTests.cs`|yes|1|3|
|`services/api/tests/Villora.ArchitectureTests/ModuleBoundaryTests.cs`|yes|18|2, 4, 11–12, 17, 21, 38, 60, 69, 78, 86, 96, 106, 109, 116, 137|
|`services/api/tests/Villora.ArchitectureTests/RepoLayout.cs`|yes|6|3, 15, 22, 27|
|`services/api/tests/Villora.ArchitectureTests/SharedKernelAllowListTests.cs`|yes|8|2, 4, 14–19|
|`services/api/tests/Villora.ArchitectureTests/Villora.ArchitectureTests.csproj`|yes|2|12|
|`services/api/tests/Villora.IntegrationTests/Commerce/DailyNeedsTests.cs`|yes|13|9–16, 18, 117, 154–156|
|`services/api/tests/Villora.IntegrationTests/CorsTests.cs`|yes|1|6|
|`services/api/tests/Villora.IntegrationTests/Geography/GeographyEndpointTests.cs`|yes|11|7–10, 12, 305, 405, 429–431, 446|
|`services/api/tests/Villora.IntegrationTests/Geography/ReferencePromoterTests.cs`|yes|11|3–7, 9, 47, 55–56, 70|
|`services/api/tests/Villora.IntegrationTests/HealthEndpointTests.cs`|yes|2|7, 16|
|`services/api/tests/Villora.IntegrationTests/HttpPipelineTests.cs`|yes|4|8, 10, 25, 27|
|`services/api/tests/Villora.IntegrationTests/Identity/HostedPreviewTests.cs`|yes|4|8, 17, 23, 42|
|`services/api/tests/Villora.IntegrationTests/Identity/SignInTests.cs`|yes|10|8–12, 14, 84, 102–104|
|`services/api/tests/Villora.IntegrationTests/PostgresMigrationTests.cs`|yes|5|7–8, 10, 43, 47|
|`services/api/tests/Villora.IntegrationTests/Support/TestPostgres.cs`|yes|3|4, 15, 60|
|`services/api/tests/Villora.IntegrationTests/Villora.IntegrationTests.csproj`|yes|2|14|
|`services/api/tests/Villora.UnitTests/CorrelationIdTests.cs`|yes|2|1, 3|
|`services/api/tests/Villora.UnitTests/Geography/GeographyReadRulesTests.cs`|yes|4|3–5, 7|
|`services/api/tests/Villora.UnitTests/Geography/LgdSnapshotBuilderTests.cs`|yes|3|1–2, 4|
|`services/api/tests/Villora.UnitTests/Identity/TestNumberSignInTests.cs`|yes|2|2, 4|
|`services/api/tests/Villora.UnitTests/ProblemDetailsSetupTests.cs`|yes|2|1, 3|
|`services/api/tests/Villora.UnitTests/RedactingJsonConsoleFormatterTests.cs`|yes|2|4, 6|
|`services/api/tests/Villora.UnitTests/SensitiveDataRedactorTests.cs`|yes|2|1, 3|
|`services/api/tests/Villora.UnitTests/Villora.UnitTests.csproj`|yes|2|12|

#### API contract and guide

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`contracts/README.md`|—|2|3|
|`contracts/openapi/villora-v1.json`|yes|3|4, 729, 2828|

#### Admin

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`apps/admin/app/layout.tsx`|—|1|5|
|`apps/admin/app/page.tsx`|—|1|8|
|`apps/admin/package.json`|—|1|2|

#### Decision records

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`docs/phase-0/adr/0002-postgresql-module-schemas.md`|—|1|9|
|`docs/phase-0/adr/0003-managed-otp-boundary.md`|—|5|8, 16, 20, 24, 43|
|`docs/phase-0/adr/0006-configurable-brand-boundary.md`|—|3|9, 19, 37|
|`docs/phase-0/adr/0007-zero-cost-preview-deployment.md`|—|1|7|
|`docs/phase-0/adr/0008-opaque-server-side-sessions.md`|—|5|11, 15, 28, 33|
|`docs/phase-0/adr/0009-commerce-module.md`|—|5|10, 14, 20|
|`docs/phase-0/adr/0010-hosted-preview-test-numbers.md`|—|3|14, 19|

#### EF migration history/metadata

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`services/api/src/Villora.Api/Persistence/Migrations/20261212125153_AddGeographyReference.Designer.cs`|yes|41|8, 12, 14, 28, 94, 140, 206, 281, 332, 408, 430, 502, 568, 605, 607, 613, 620, 622, 629, 631, 638, 640, 646, 648, 655, 657, 663, 668, 675, 677, 684, 686, 692, 699, 701, 707, 714, 716, 721, 727, 733|
|`services/api/src/Villora.Api/Persistence/Migrations/20261212125153_AddGeographyReference.cs`|yes|1|6|
|`services/api/src/Villora.Api/Persistence/Migrations/20261215053437_AddIdentitySessions.Designer.cs`|yes|55|8, 12, 14, 28, 87, 153, 199, 265, 340, 391, 467, 489, 561, 627, 664, 723, 759, 841, 863, 897, 899, 905, 912, 914, 921, 923, 930, 932, 938, 940, 947, 949, 955, 960, 967, 969, 976, 978, 984, 991, 993, 999, 1006, 1008, 1013, 1019, 1025, 1032, 1034, 1040, 1042, 1049, 1051, 1058, 1060|
|`services/api/src/Villora.Api/Persistence/Migrations/20261215053437_AddIdentitySessions.cs`|yes|1|6|
|`services/api/src/Villora.Api/Persistence/Migrations/20261215064856_AddDailyNeedsCommerce.Designer.cs`|yes|72|8, 12, 14, 28, 87, 128, 247, 289, 339, 398, 451, 517, 563, 629, 704, 755, 831, 853, 925, 991, 1028, 1087, 1123, 1205, 1227, 1261, 1263, 1268, 1275, 1277, 1284, 1286, 1292, 1299, 1301, 1308, 1310, 1316, 1323, 1325, 1332, 1334, 1341, 1343, 1349, 1351, 1358, 1360, 1366, 1371, 1378, 1380, 1387, 1389, 1395, 1402, 1404, 1410, 1417, 1419, 1424, 1430, 1436, 1443, 1445, 1451, 1453, 1460, 1462, 1469, 1471, 1478|
|`services/api/src/Villora.Api/Persistence/Migrations/20261215064856_AddDailyNeedsCommerce.cs`|yes|1|6|
|`services/api/src/Villora.Api/Persistence/Migrations/VilloraDbContextModelSnapshot.cs`|yes|73|7, 11, 13–14, 25, 84, 125, 244, 286, 336, 395, 448, 514, 560, 626, 701, 752, 828, 850, 922, 988, 1025, 1084, 1120, 1202, 1224, 1258, 1260, 1265, 1272, 1274, 1281, 1283, 1289, 1296, 1298, 1305, 1307, 1313, 1320, 1322, 1329, 1331, 1338, 1340, 1346, 1348, 1355, 1357, 1363, 1368, 1375, 1377, 1384, 1386, 1392, 1399, 1401, 1407, 1414, 1416, 1421, 1427, 1433, 1440, 1442, 1448, 1450, 1457, 1459, 1466, 1468, 1475|

#### Expo app, tools and tests

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`apps/mobile/__tests__/releaseSigning.test.ts`|—|2|30, 32|
|`apps/mobile/app.config.ts`|—|10|11, 23–25, 32, 40, 57–58, 60, 87|
|`apps/mobile/app/(tabs)/daily-needs.tsx`|—|1|4|
|`apps/mobile/app/(tabs)/orders.tsx`|—|1|5|
|`apps/mobile/app/(tabs)/shop/[sellerId].tsx`|—|1|13|
|`apps/mobile/app/delivery.tsx`|—|1|16|
|`apps/mobile/app/seller.tsx`|—|1|17|
|`apps/mobile/app/village.tsx`|—|1|6|
|`apps/mobile/eas.json`|—|2|11, 16|
|`apps/mobile/metro.config.js`|—|3|2, 9, 39|
|`apps/mobile/package.json`|—|4|2, 14–15, 27|
|`apps/mobile/plugins/withReleaseSigning.js`|—|17|1, 4–7, 13–18, 22–24, 28|
|`apps/mobile/scripts/generate-brand-assets.py`|—|1|2|
|`apps/mobile/scripts/serve-spa.mjs`|—|2|26, 47|
|`apps/mobile/scripts/smoke/cdp.mjs`|—|1|14|
|`apps/mobile/scripts/smoke/connected-flow.mjs`|—|2|22, 146|
|`apps/mobile/scripts/smoke/sign-in-flow.mjs`|—|4|3–4, 19, 79|
|`apps/mobile/src/api/account.ts`|—|1|1|
|`apps/mobile/src/api/config.ts`|—|1|2|
|`apps/mobile/src/api/nativeSession.ts`|—|1|9|
|`apps/mobile/src/api/useApiStatus.ts`|—|3|1, 28|
|`apps/mobile/src/api/villora.ts`|yes|1|1|
|`apps/mobile/src/components/OrderCard.tsx`|—|1|3|
|`apps/mobile/src/data/types.ts`|—|1|6|
|`apps/mobile/src/state/storage.ts`|—|1|5|
|`apps/mobile/src/state/useSelectedVillage.ts`|—|1|1|

#### GitHub automation

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.github/workflows/android-apk.yml`|—|11|11, 34, 80, 82–85, 89, 92, 101|
|`.github/workflows/ci.yml`|—|13|37, 40, 42–43, 47, 51, 63–64, 76, 118, 148, 152–153|

#### Local infrastructure

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`infra/compose/compose.yaml`|—|7|3, 11–12, 20, 22, 28|

#### NuGet lockfiles

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`services/api/src/Villora.Api/packages.lock.json`|yes|27|209, 212, 215, 218, 221, 225, 228, 232, 235, 238, 241, 244, 247, 250, 253, 257, 260, 264, 267, 270, 273, 276, 279, 282, 285, 288, 291|
|`services/api/src/Villora.Modules.Administration/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Announcements/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Audit/packages.lock.json`|yes|1|95|
|`services/api/src/Villora.Modules.Commerce/packages.lock.json`|yes|1|95|
|`services/api/src/Villora.Modules.Community/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Directory/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Events/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Geography/packages.lock.json`|yes|1|95|
|`services/api/src/Villora.Modules.Identity/packages.lock.json`|yes|1|95|
|`services/api/src/Villora.Modules.Media/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Moderation/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Notifications/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.Modules.Trust/packages.lock.json`|yes|1|5|
|`services/api/src/Villora.SharedKernel/packages.lock.json`|yes|0|—|
|`services/api/tests/Villora.ArchitectureTests/packages.lock.json`|yes|42|223, 228–241, 244, 247, 250, 253, 256, 260, 263, 267, 270, 273, 276, 279, 282, 285, 288, 292, 295, 299, 302, 305, 308, 311, 314, 317, 320, 323, 326|
|`services/api/tests/Villora.IntegrationTests/packages.lock.json`|yes|42|262, 267–280, 283, 286, 289, 292, 295, 299, 302, 306, 309, 312, 315, 318, 321, 324, 327, 331, 334, 338, 341, 344, 347, 350, 353, 356, 359, 362, 365|
|`services/api/tests/Villora.UnitTests/packages.lock.json`|yes|42|223, 228–241, 244, 247, 250, 253, 256, 260, 263, 267, 270, 273, 276, 279, 282, 285, 288, 292, 295, 299, 302, 305, 308, 311, 314, 317, 320, 323, 326|

#### Operator guides and operational evidence

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`docs/operations/android-apk.md`|—|33|11, 21, 26–34, 37, 43, 45–46, 53, 70, 102–103, 153, 172, 175, 177, 192, 194|
|`docs/operations/ap-geography/auth-comparison.md`|—|1|3|
|`docs/operations/ap-geography/import-handoff.md`|—|4|27–30|
|`docs/operations/ap-geography/importing.md`|—|8|20, 40, 48–49, 52, 59|
|`docs/operations/ap-geography/source-register.md`|—|4|13, 72, 78, 80|
|`docs/operations/hosted-preview.md`|—|10|5, 17, 27–28, 50, 63–64, 66, 83|
|`docs/operations/local-setup.md`|—|24|47–48, 68, 81, 87–89, 92, 98, 109, 122–123, 129, 132, 142, 145, 153, 164–165, 178, 185|
|`docs/operations/local-sign-in.md`|—|11|3, 12–13, 21–22, 32–33, 46|
|`docs/operations/web-demo.md`|—|6|1, 3, 26–27, 51|

#### Phase-0 planning

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`docs/phase-0/README.md`|—|5|1, 10, 35–37|
|`docs/phase-0/api-contract.md`|—|1|61|
|`docs/phase-0/architecture.md`|—|22|18, 42, 68, 99, 235, 243–256, 258–260|
|`docs/phase-0/authentication-options.md`|—|12|19, 31, 40, 42–43, 53–54, 64, 99|
|`docs/phase-0/decisions-required.md`|—|1|50|
|`docs/phase-0/domain-model.md`|—|3|26, 29, 265|
|`docs/phase-0/product-and-scope.md`|—|4|7, 9, 11, 137|
|`docs/phase-0/testing-strategy.md`|—|1|120|

#### Resident locale values

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`apps/mobile/src/i18n/locales/en.json`|—|9|3, 30, 36, 208, 221–222, 254, 343, 361|
|`apps/mobile/src/i18n/locales/te.json`|—|9|3, 30, 36, 208, 221–222, 254, 343, 361|

#### Root, Docker/Render and orchestration

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.editorconfig`|—|1|34|
|`.gitleaksignore`|—|1|6|
|`Dockerfile`|—|9|1, 15, 20, 28–29, 44|
|`README.md`|—|5|1, 3, 31–33|
|`package.json`|—|6|2, 5, 11, 14, 18–19|
|`pnpm-lock.yaml`|—|1|232|
|`render.yaml`|—|3|1, 6, 20|
|`scripts/demo.mjs`|—|3|2, 34, 43|

#### Source artwork

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`apps/mobile/assets/images/adaptive-icon.png`|—|0|—|
|`apps/mobile/assets/images/favicon.png`|—|0|—|
|`apps/mobile/assets/images/icon.png`|—|0|—|
|`apps/mobile/assets/images/splash-icon.png`|—|0|—|

#### Specs / andhra-geography-village-governance

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.kiro/specs/andhra-geography-village-governance/adr-session-model.md`|—|5|1, 9, 56–57|
|`.kiro/specs/andhra-geography-village-governance/api-contracts.md`|—|4|5, 26, 40|
|`.kiro/specs/andhra-geography-village-governance/design.md`|—|5|7, 9, 92|
|`.kiro/specs/andhra-geography-village-governance/geography-import.md`|—|1|62|
|`.kiro/specs/andhra-geography-village-governance/requirements.md`|—|3|5, 20, 35|
|`.kiro/specs/andhra-geography-village-governance/task-2-identity-plan.md`|—|3|17, 21, 25|

#### Specs / daily-needs-orders

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.kiro/specs/daily-needs-orders/design.md`|—|2|5|
|`.kiro/specs/daily-needs-orders/requirements.md`|—|4|7, 18, 25|

#### Specs / platform-foundation

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.kiro/specs/platform-foundation/design.md`|—|10|10–11, 17, 19, 24, 32–36|
|`.kiro/specs/platform-foundation/requirements.md`|—|6|4–5, 15, 29, 59|
|`.kiro/specs/platform-foundation/tasks.md`|—|3|8, 34|

#### Specs / resident-web-demo

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.kiro/specs/resident-web-demo/design.md`|—|1|18|
|`.kiro/specs/resident-web-demo/requirements.md`|—|3|4, 9, 30|
|`.kiro/specs/resident-web-demo/tasks.md`|—|1|27|

#### Specs / villora-foundation

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.kiro/specs/villora-foundation/design.md`|yes|1|1|
|`.kiro/specs/villora-foundation/requirements.md`|yes|3|1, 36, 43|
|`.kiro/specs/villora-foundation/tasks.md`|yes|2|1, 38|

#### Steering

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`.kiro/steering/architecture.md`|—|1|1|
|`.kiro/steering/coding.md`|—|1|6|
|`.kiro/steering/cross-platform.md`|—|2|1, 7|
|`.kiro/steering/product.md`|—|5|1, 3, 8, 13, 15|
|`.kiro/steering/security-privacy.md`|—|1|1|
|`.kiro/steering/ux-accessibility.md`|—|1|6|

#### Workspace libraries and codegen

|File|Path match|Occurrences|Lines|
|---|---|---:|---|
|`packages/api-client/package.json`|—|2|2, 9|
|`packages/api-client/src/index.ts`|—|3|7, 11|
|`packages/tooling/package.json`|—|1|2|
