# OorSabha cross-platform parity

Permanent rule (owner decision 2026-12-16). A resident-facing feature is complete only when it works on **desktop web, mobile web and the installed Android APK**, in English and Telugu. The Next.js admin portal may stay web-only; any admin capability also shown in the resident app uses the same server-side permissions on every platform.

## Build once

- Implement resident features once in `apps/mobile` (Expo Router + React Native Web). Share API clients (`@villora/api-client`, `src/api/*`), validation, localization keys, state, design tokens and components.
- Platform-specific code only where a native capability, security or accessibility requires it (for example SecureStore on Android vs HttpOnly cookies on web). Keep the behaviour and the API contract identical.
- Never create a separate web-only or Android-only implementation of the same screen. Keep iOS compatibility (no Android-only APIs without a fallback).

## Acceptance checklist (copy into each feature's tasks)

| Check | Desktop web | Mobile web | Android APK |
|---|---|---|---|
| Main flow works end to end against the API | | | |
| English and Telugu, long labels wrap, Telugu renders | | | |
| Loading, empty, error and retry states | | | |
| Poor network: slow, offline, request timeout, retry without duplicates | | | |
| Signed out, signed in, wrong role (server refuses) | | | |
| Accessibility: labels, 44×44 targets, focus order, contrast, screen reader (TalkBack on Android) | | | |

## Android evidence levels

Record each separately; never infer one from another, and never report Android completion from web testing.

1. **Built:** the APK workflow succeeded (run ID, versionCode, signing certificate SHA-256).
2. **Installed:** installed and launched on a named device (model, Android version).
3. **Tested on device:** each checklist row exercised on that device against the named backend URL.
