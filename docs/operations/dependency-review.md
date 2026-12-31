# Dependency review · 31 December 2026 UTC

Read-only snapshot of [lokeshvenkat17/OorSabha](https://github.com/lokeshvenkat17/OorSabha): 12 open PRs against `main`, no open issues. Latest main CI [53026806515](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53026806515) at `6b2f433`: backend/OpenAPI, TypeScript, secret scan and hosted-image build passed. This is not a re-test of any PR.

## Open PRs

Diffs are against each PR's base; the linked CI run is the check rollup observed for its head. All secret scans passed. B = backend/OpenAPI, T = TypeScript workflow (includes audit and format), I = preview image; `—` = no image check reported. Refresh candidates against current main and require current checks before merging.

| PR | Actual change | B/T/I · CI run | Disposition and evidence |
|---|---|---|---|
| 1 | CI and APK workflows: setup-node SHA `949feb2` → `8fccf15` (7.1.0 → 7.2.0) | ✓/✗/— · [48597973591](https://github.com/lokeshvenkat17/OorSabha/actions/runs/48597973591) | Refresh pinned-action candidate. T failed the historical audit (2 high, 1 critical), not Node setup. No APK check. |
| 3 | Admin, mobile and API client TypeScript ~6.0.3 → ~7.1.2 plus JS lock | ✓/✗/✗ · [53009483202](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53009483202) | Block major: API client generation fails reading `createKeywordTypeNode` in both T and I. Coordinate generator support first. |
| 4 | Mobile react-native-screens ~4.30.1 → ~4.31.0 plus lock | ✓/✓/— · [49488056911](https://github.com/lokeshvenkat17/OorSabha/actions/runs/49488056911) | Hold for Expo compatibility: installed SDK expects ~4.30.1. Green JS checks do not test native navigation. |
| 5 | Both apps react-dom 19.3.0 → 19.3.1 plus lock; no React bump | ✓/✓/✓ · [53025234046](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53025234046) | Coordinate React/renderer and Expo (expects 19.3.0). The refreshed image passes; CI does not establish runtime renderer compatibility. |
| 6 | Both apps ESLint ^9.39.5 → ^10.17.0 plus lock | ✓/✗/✗ · [53009477940](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53009477940) | Block major: mobile lint rule `react/display-name` calls missing `getFilename`; I separately failed on CA1861. Update compatible configs/plugins together. |
| 7 | Root Prettier 3.10.1 → 3.10.2 plus lock | ✓/✓/— · [49488046099](https://github.com/lokeshvenkat17/OorSabha/actions/runs/49488046099) | Low-risk dev patch candidate; recheck format on current main. |
| 8 | Local dotnet-ef tool manifest only: 10.0.15 → 11.0.1, reformats commands array | ✓/✗/— · [48598366954](https://github.com/lokeshvenkat17/OorSabha/actions/runs/48598366954) | Defer major; keep CLI aligned with EF 10. T failed format on that manifest. |
| 9 | Central MVC.Testing 10.0.15 → 10.0.16 and integration-test lock | ✓/✗/— · [48598596866](https://github.com/lokeshvenkat17/OorSabha/actions/runs/48598596866) | Test-only patch candidate; backend passed, T failed historical audit (2 high, 1 critical). Refresh locks/checks. |
| 10 | Central AspNetCore.OpenApi 10.0.15 → 10.0.16 and API lock only | ✗/✗/— · [48598807661](https://github.com/lokeshvenkat17/OorSabha/actions/runs/48598807661) | Repair before merge: NU1004 in dependent test projects on locked restore; regenerate solution locks, check contract. T also failed historical audit. |
| 11 | Central EF Core, Design, Relational, Abstractions 10.0.15 → 10.0.16 and nine API/module/test locks | ✓/✓/✓ · [53024582765](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53024582765) | Coordinated EF 10 patch candidate; rerun locked restore and integration tests on refreshed base. |
| 12 | Central ApiDescription.Server 10.0.15 → 11.0.1 and API lock | ✗/✗/— · [48599211829](https://github.com/lokeshvenkat17/OorSabha/actions/runs/48599211829) | Defer major on .NET 10: OpenAPI build's `dotnet-getdocument` failed (MSB3073); T separately failed historical audit. |
| 14 | CI only: oasdiff breaking-action SHA `14ca700` → `3fe3c9d` (0.2.1 → 0.2.8) | ✓/✗/— · [51510218090](https://github.com/lokeshvenkat17/OorSabha/actions/runs/51510218090) | Refresh pinned-action patch candidate. Backend passed; T failed historical audit (1 high, GHSA-wp8c-jm64-5g84). |

## Local pnpm inventory

Earlier local snapshot (not rerun during GitHub preflight). Node 24.22.3, pnpm 12.21.0. `pnpm audit --json`: 1,160 dependencies, **10 moderate, 4 low**, none high/critical. `pnpm audit --prod --json`: 619 dependencies, **3 moderate**, none low/high/critical. `pnpm audit --audit-level high` exited 0. Only minimatch 10.2.6 (not 9.0.9) and ua-parser-js 1.0.41 appear in the production-only findings. Counts are package/advisory entries (one GHSA names two packages), not counts of affected end users. Dependency presence does not establish that a code path runs on a device or server.

| Package/version reported (full graph) | GHSA | Severity | Patched floor reported | Triage |
|---|---|---|---|---|
| minimatch 9.0.9, 10.2.6 | g3hv-75wg-m249 | Moderate | 11.0.1 | Production graph via Expo fingerprint; coordinate Expo upgrade. |
| minimatch 9.0.9, 10.2.6 | c859-jr93-m5j4 | Moderate | 11.0.8 | Same Expo/tooling family; check supported majors. |
| ua-parser-js 1.0.41 | xmcr-vgrj-vxj8 | Moderate | 1.0.42 | Production graph via react-native-web → fbjs; prioritize compatible patch and web regression checks. |
| glob 10.5.0 | 3g3m-2fjr-6pw4 | Moderate | 14.0.0 | Full graph only, Jest coverage/test-exclude. |
| glob 13.0.7 | qxr8-q827-836c | Moderate | 14.0.6 | Full only, Jest reporters. |
| glob 10.5.0, 13.0.7 | ph72-6qx5-m2gq | Moderate | 15.0.5 | Full only, Jest tooling. |
| glob 10.5.0, 13.0.7 | w4g8-mp59-hhc3 | Low | 15.0.14 | Full only, Jest tooling. |
| minimatch 11.0.9 | 3924-r96c-gp9w | Low | 11.0.10 | Full only, ESLint/TypeScript parser. |
| minimatch 11.0.9 | p9q2-3w37-w9wr | Moderate | 11.0.25 | Same parser tooling. |
| minimatch 11.0.9 | 49wm-jrhm-7jr8 | Low | 11.0.12 | Same parser tooling. |
| minimatch 11.0.9 | 2mvf-44v5-7m6v | Low | 11.0.11 | Same parser tooling. |
| minimatch 11.0.9 | 69rp-mmxg-f33g | Moderate | 11.0.23 | Same parser tooling. |
| @isaacs/nonrecursive-glob-match 1.1.0 | 69rp-mmxg-f33g | Moderate | 1.1.11 | Transitive via minimatch in parser tooling. |
| minimatch 11.0.9 | x3pc-7mcg-p4r2 | Moderate | 11.0.14 | Same parser tooling. |

Advisory IDs above omit the `GHSA-` prefix. Prefer compatible parent updates and rerun both audits; do not force a global glob/minimatch major across disjoint consumers. Inventory only: no dependency, lockfile, override or hosted state changed.
