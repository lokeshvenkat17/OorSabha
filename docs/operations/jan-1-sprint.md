# January 1, 2027 IST delivery checkpoint

Repository `lokeshvenkat17/OorSabha` (numeric ID 1441131993), personal account only. No cloud resources created, no hosted migrations, no release signing. `git log --oneline e0775d9..origin/main` gives the exact change set; `gh run list -w CI --branch main` gives the remote gate per pushed batch.

| Scope | Implemented / tested | Outstanding |
|---|---|---|
| Baseline resident/Commerce | Previous local connected desktop/mobile tests, settlement, and prior debug emulator-targeted APK build. No commerce changes in this sprint. | Hosted and physical device still pending. |
| Phase 2 admin | [Connected grant → edit → revoke](connected-admin.md); [phase ledger](phase-2-evidence.md). Contacts `9f43e87` [green](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53047683263); lifecycle, redacted audit and succession `5f56ffe` [green](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53050169772). | Independent contact reviewer and two-person platform succession key custody are operating gates. Browser evidence for new contact/lifecycle/audit panels uses intercepted responses; PostgreSQL/HTTP tests are independent. |
| Phase 3 community | Community-owned posts, comments and acknowledgements; Moderation-owned reports. Direct text publication, owner edits/deletes, keyset reads, edits timestamped, generic author labels, private categories, duplicate protection, account budget and scoped staff removal. HTTPS is required for staff. Resident flows exercised in desktop English and mobile Chrome Telugu against local API+PostgreSQL; staff queue browser uses intercepted responses. | No images, verified profile-name publication, installed APK or TalkBack evidence. Retention/purge limits must be agreed before real users. |
| Phase 4 review workflows | Separate approved work: draft → submit → independent decision → publish; no resident submission automatically visible. | Event/announcement status is recorded in subsequent entries below; no teaser tiles. |
| Phase 5 communication | Approved: SignalR village chat, history/authorization, reporting, blocking, notifications. | Not implemented. |
| Phase 6 marketplace | Existing Daily Needs is operational locally. | Pickup and wider storefront/category scope not implemented. No new payment model. |
| Phases 7–10 | Jobs/services, inventory, CRM and Help Desk are approved directions with scoped designs. | No workflows built for these phases. |

Migrations since `e0775d9`: `ReviewedInstitutionalContacts`, `CommunityLifecycle`, `CommunityTextParticipation`, `CommunityTextEditTime` (nullable column). Tested on disposable PostgreSQL 19. No migration applied to the original local DB this sprint. Preserve backups, read the release instructions, and use the controlled migration path before deployment.
