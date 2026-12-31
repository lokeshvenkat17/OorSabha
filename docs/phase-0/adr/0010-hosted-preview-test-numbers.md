# ADR 0010: Self-hosted preview test-number sign-in

- **Status:** Accepted
- **Date:** 2026-12-16
- **Approved by:** Product owner
- **Amends:** [ADR 0007](0007-zero-cost-preview-deployment.md) (its Firebase test-number line) and the task 2 rule that the test-number provider never runs on a deployed host. [ADR 0003](0003-managed-otp-boundary.md) (provider boundary) and [ADR 0008](0008-opaque-server-side-sessions.md) (sessions) are unchanged.

## Context

Real SMS OTP to Indian numbers is not free with any provider. Firebase sends verification SMS only on its paid Blaze plan ([limits](https://firebase.google.com/docs/auth/limits)); MSG91 needs paid DLT registration; Twilio's trial expires after 30 days and only reaches verified numbers. Using Firebase only for its fictional test numbers would add native SDKs and reCAPTCHA to web and Android for no security gain. The owner decided not to activate any billing.

## Decision

The hosted preview uses Villora's own test-number provider, behind the same provider boundary a real SMS provider will use later.

- **Configuration:** `Identity:HostedPreview:Enabled` plus 1–50 `Numbers:{n}:Phone|Code|Subject` entries, set only as host secrets (Render environment variables). Nothing is committed.
- **Codes:** 8–12 digits, not one repeated digit and not an ascending or descending run. Each number has its own code; every number and subject appears once. There is no universal code and no bypass.
- **Accounts:** a configured number signs in only if its subject also has an operator enrollment in the database (`identity enroll --provider preview`). Unknown numbers get the same answer as known ones and can never verify, so one number cannot sign in as another person.
- **Separate issuer:** hosted identities use `urn:villora:hosted-preview`; local Development ones use `urn:villora:local-fake`. Neither can sign in as the other.
- **Limits:**
  - per number: one code request per minute, three per hour, five wrong codes then a 15-minute pause, ten wrong codes per UTC day then locked until tomorrow;
  - across all numbers: 200 code requests and 60 wrong codes per UTC day (configurable within bounds), then sign-in pauses until tomorrow;
  - per network address, behind Render's proxy via one trusted forwarded hop: the existing request limits.
- **Startup refuses** a weak code, a duplicate number or subject, no numbers, both providers enabled, the local fake outside Development, or a missing session hashing key.
- The sign-in screens keep saying that preview sign-in does not verify a real phone number.

## Consequences

- One sign-in behaviour on web and Android, with no third-party service and no cost.
- In-memory counters reset when the free service sleeps or restarts. Brute force stays impractical: 10^8 or more possible codes, with five tries per 15 minutes per number and daily caps.
- Anyone who reads the host's environment variables can sign in as the preview identities. Keep Render access to the owner.
- Replacing this provider with real SMS means adding one adapter that returns a verified `(issuer, subject)`; sessions, accounts and screens stay the same.
