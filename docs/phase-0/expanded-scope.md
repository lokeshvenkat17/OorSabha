# OorSabha: integrated scope and roadmap

**Product Owner decision, 31 December 2026:** OorSabha is the official product name (formerly Villora). The rural community and business ecosystem is approved as long-term direction. Detailed requirements, role grants, new modules and release scope below remain proposals. Design tokens and neutral placeholders are temporary; no logo decision was made.

## What governs the plan

| Status | Direction | Source and consequence |
|---|---|---|
| Approved foundation | Within one minute a person can see what matters in the selected village and take an action. Notices, events, discussions and sourced local information share Home with Daily Needs. | [Product scope](product-and-scope.md) and [base roadmap](roadmap.md). Following a village says nothing about residence. |
| Approved exception, 15 Dec 2026 | Daily Needs is the primary income feature, not a general licence for commerce. Registered sellers supply goods; assigned agents collect cash or UPI in person. Commission on delivered orders only. | [Commerce decision](adr/0009-commerce-module.md), [approved requirements](../../.kiro/specs/daily-needs-orders/requirements.md). These supersede the original blanket exclusion of orders and commission **only for Daily Needs**. |
| Approved direction, 16 Dec 2026 | Open resident access after sign-in; ordinary posts publish directly; events and announcements require independent approval followed by publication. Village Admins are assigned per village; Platform Admins govern assignments. | [Dated decisions](../../.kiro/specs/andhra-geography-village-governance/requirements.md) supersede older join queues, contributor restrictions and Moderator role. They do not certify implementation. |
| Approved preview constraints | ₹0, named adult testers, 1–3 curated communities. Published reference coverage in Narayanavanam (LGD 5400) and Nagari (5406) is not blanket operational activation. Self-hosted enrolled preview identities do not verify real phones. | [ADR 0007](adr/0007-zero-cost-preview-deployment.md) as amended by [ADR 0010](adr/0010-hosted-preview-test-numbers.md). Open village access is not public preview registration. |
| Planned separately | Village chat belongs in Community (Feed / Chat, unread badge), using SignalR in the existing API and PostgreSQL history. Voice and video need their own safety, privacy and relay-cost review. | Direction only. Do not enable messaging or repurpose it for business enquiries or support. |
| Proposed only | Marketplace discovery, jobs/services, seller CRM, stock control and Help Desk. See [business capability briefs](business-capabilities.md) for candidate requirements and tests. | No new role, module, table, endpoint, app tile, revenue stream or launch geography approved. Any prioritization below is conditional. |

## One product, distinct journeys

Home answers “what is happening here?” and “what can I order?” Keep Home, Community, Create, Notifications and More as the five destinations. Daily Needs opens from Home or More. My Orders and separate Seller and Delivery sign-in entries live under More; a portal is a choice of task, never a grant of authority. Create remains Post, Announcement and Event with review expectations shown. The Next.js operations console may remain web-only. Resident and partner journeys use the same Expo screens on desktop web, mobile web and installed Android, in English and Telugu.

The following arrows mean **depends on**, not a data feed or a permission grant. Solid lines show approved dependencies; dotted lines end at work that still needs a spec decision.

```mermaid
flowchart TD
  A[Preview identity and published LGD geography] --> B[Resident relationship and village governance]
  B --> C[Community Home: posts, notices, events, directory]
  A --> D[Daily Needs: seller catalog and customer request]
  D --> E[Seller decision, agent fulfilment, collection and commission]
  B -.-> F[Community chat: separate spec]
  B -.-> G[Marketplace discovery]
  G -.-> H[Jobs and services: separate safety review]
  D -.-> I[Seller inventory]
  E -.-> J[Seller CRM: separate purpose and consent]
  B -.-> K[Private Help Desk]
  E -.-> K
```

## Delivery gates, in dependency order

These are evidence gates rather than calendar commitments. The community and Daily Needs tracks can move in parallel after identity and geography; neither has to wait for the proposed business suite.

| Gate | Deliver or decide | Exit evidence and stop condition |
|---|---|---|
| A. Establish a usable preview | Rehearse one Render Free service serving API and Expo web, Neon Free database, direct Android distribution. Label Preview and explain test sign-in. Import official geography with provenance, distinguish published names from staffed communities. | Owner authorizes provisioning; named testers and support owner, HTTPS, recovery rehearsal and caps below free limits. No billing method or overage; stop affected operation at cap. If private validated free media storage is unavailable, stay text-only. |
| B. Establish village authority | Persist selection with automatic resident relationship; no approval wait. Keep LGD records read-only. Deliver scoped staff assignment/revocation and TOTP before enabling admin writes. | Same resident switches villages without gaining staff rights. A Village Admin edits community information only for their assigned village. After revocation the next request fails even with a live session. |
| C. Complete the community loop | Deliver direct posts with reporting, blocks and removal; private submission → independent approval → publish for events/notices. Sourced directory contacts, correction, appeal and accountable moderation precede wider participation. | Two-village tests cover private drafts, self-review denial, revisions, expiry and separate publication. Verify deletion, redaction and audit. No Critical alerts, real verification badges or dependable scheduled reminders on sleeping compute. |
| D. Prove Daily Needs end to end | Anonymous catalog by published mandal; signed-in customer orders from one seller; seller accepts/rejects; one in-mandal agent claims and records exact in-person collection. Preserve server price and commission snapshots. | Simulate retry after lost response, two agents racing, seller suspension and wrong-shop read. Reconcile one delivered order to one commission; rejected/cancelled orders earn none. Record Android and browser evidence. No gateway, medicine sales, live tracking or real orders during synthetic preview. |
| E. Stabilize and decide on operation | Measure whether residents can find a notice/event and start Daily Needs unaided within a minute. Review failed orders, privacy incidents, report backlog, accessibility and quota headroom with named owners. | Close high-impact issues before expansion. Before real orders: owner obtains Indian e-commerce/grievance, GST/TCS and applicable FSSAI review, signed seller/agent collection and settlement terms, cancellation/refund policy and retention limits. Hosted HTTPS alone is insufficient. |
| F. Select one expansion experiment | Use repeated observed problems: stock-related rejection → inventory; unresolved requests → Help Desk; unmet discovery demand → Marketplace; repeat customers requesting follow-up → CRM. Jobs/services requires distinct fraud and labour review even if discovery works. | Owner records the problem, baseline, proposed outcome, bounded cohort, operating owner, cost ceiling and stop threshold before approving one requirements/design/tasks set. Use synthetic walkthroughs first. No obligation to build the next capability. |
| G. Reassess before widening | Review experiment outcome, moderation and support load, deletion evidence, operating cost and device results. Consider chat separately; do not treat calls, bookings, rentals, property, ads, premium placement or subscriptions as a natural next release. | Stop or narrow if safety, usefulness, staffing or cost gate fails. Public registration, real SMS, increased geography, public distribution and any new monetization need separate approval. |

## Evidence today versus work remaining

- [Governance task ledger](../../.kiro/specs/andhra-geography-village-governance/tasks.md): official reference reads cover 46 villages across the two mandals. Hosted preview preparation is recorded, not provisioning evidence. Open-access selection, staff controls, connected moderation and publication still have open tasks.
- [Resident demo ledger](../../.kiro/specs/resident-web-demo/tasks.md): browser walkthroughs establish layout and demo interactions, not authorization or real backend success. Never fall back to fictional village data on a connected error.
- [Daily Needs ledger](../../.kiro/specs/daily-needs-orders/tasks.md): HTTP/PostgreSQL checks and a 15-check Chrome order flow are recorded. APK builds are recorded (49488521480 and 49492134796); no installation or on-device test is recorded there. No claim of release readiness.
- For each slice record the six-row [platform matrix](business-capabilities.md#release-evidence-for-each-proposed-slice). Built = workflow run, versionCode, certificate SHA-256; installed = model, Android version, launch; tested = results per row against a named backend. One level does not establish the next.

## Decision ownership

The product owner decides whether to fund or admit any new scope, appoint operators, approve retention and pursue legal review. Village Admins curate community information, not the official geographic register or private commerce records. The engineering lead should present an access matrix, reviewed contract, quota estimate, migration/rollback and negative tests before implementation; the Telugu reviewer and named testers supply usability evidence. Carry unresolved blockers from the [decision register](decisions-required.md) forward explicitly. These drafts do not resolve them or authorize deployment.

## Proposed delivery sequence

0. Stabilization and display rebrand; preserve identity compatibility and green CI.
1. Hosted preview and physical Android evidence for existing Daily Needs (do not reimplement it).
2. Persist open resident access; scoped assignments and privileged TOTP; village information; posts, unified Create and review-then-publish events/notices.
3. Moderation and reporting, then village SignalR chat inside Community; notifications.
4. Marketplace storefronts around the existing Commerce catalog and order lifecycle.
5. Jobs and local service listings with private applications/enquiries and moderation.
6. Inventory reservation and stock movements for the same product IDs.
7. Consent-based CRM for businesses that actually need follow-up.
8. Help Desk with private business, platform and village queues, separate from moderation.
9. Accessibility, Telugu review, security and performance are gates at every phase; use measured outcomes and quota headroom before wider rollout or analytics.

Business workflows default to the shared Expo app. A responsive web-first exception for a complex staff dashboard needs explicit approval, an equivalent essential phone journey and a documented gap. Do not add roadmap teaser tiles.
