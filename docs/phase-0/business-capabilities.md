# Proposed business capabilities: decision briefs

**Status: proposals for review, not Phase 1 commitments.** Read the [integrated roadmap](expanded-scope.md) and [Daily Needs design](../../.kiro/specs/daily-needs-orders/design.md) first. The approved system sells products from one seller per order, with in-person collection and a per-seller commission. It has product availability, not a warehouse ledger; a fulfilment contact, not a marketing contact; a grievance obligation, not a staffed Help Desk. Do not change that contract to anticipate these proposals.

## Authority and data boundaries

Use authenticated identity, current account state, resource owner and lifecycle on every request, including lists, counts, search, detail, mutations and downloads. Match village, mandal, business, organization and assignment only where the operation requires them. A filtered client screen cannot enforce scope. A resident can hold more than one assignment but permissions never flow from one assignment to another.

| Actor or assignment | May do | Must not gain |
|---|---|---|
| Visitor / signed-in resident | Browse approved Daily Needs catalog; signed-in resident orders and sees own history. Proposed: browse published listings per approved audience, manage own enquiries and tickets. | Other customers’ records, public membership lists, staff powers via village selection. |
| Active seller (operator-enrolled) | Own products, shop orders and seller decisions. Proposed: own shop stock and explicitly consented CRM records. | Another shop’s stock, applicants, customers, or the ability to reuse delivery phones for promotion. |
| Active delivery agent (operator-enrolled) | Eligible unassigned orders within own mandal with no private contact details; full fulfilment details only on own assignment as needed. | Seller CRM, applicant identity, unassigned addresses, commission settings, ticket queues. |
| Proposed listing owner / employer / service provider | Maintain own approved-scope listings and respond to enquiries directed to those listings. Organization representation, if allowed, needs a current scoped assignment and valid organization verification. | Automatic seller enrollment, organization badge, access to resident directory or applicant contact lists. |
| Village Admin | TOTP; own assigned village community review and moderation. Proposed public-listing review only if a specific capability is approved; independent reviewer, recorded reason. | Other villages, applicant or CRM data, order addresses, stock edits or global Help Desk access. No separate Moderator role. |
| Platform Admin / commerce operator | TOTP for staff, recent authentication for high-impact actions. Platform Admin assigns/revokes village roles. Existing audited commerce operator provisions sellers/agents, sets rates and runs scoped reports. | Blanket access to private tickets or customer records. An operator command is not a resident-app role or an entitlement for every admin. |
| Proposed support assignee | Only explicitly routed queue/case, permitted fields and current assignment, with privileged staff assurance. Assignment changes audited. | Arbitrary resident lookup, private moderation evidence, refunds, order transitions, stock adjustments or role grants. |

A revoked assignment fails on the next request; suspend or delete an account and revoke session/device access immediately. Keep the current redacted, append-only administrative audit (actor, scope, target, reason code, UTC timestamp, correlation ID). Never put contact data, messages or evidence in an audit reason, notification preview, URL or log. Separate private fields from public read models; conceal out-of-scope objects. Do not export records by default.

## Marketplace — find an offer, not a second checkout

**Need.** A resident wants to find produce, crafts or local goods without searching community posts. Candidate first slice: a bounded, expiry-based catalog of offers and private, structured enquiries. Daily Needs remains the only approved order flow. No listing fees, paid ranking, ratings, payments, chat or delivery promise.

**Requirements and design.** An eligible owner selects an allowed category, supplies title, description, unit, price or explicitly labelled enquiry-only terms, service village and expiry. Use stable geographic IDs, not inferred residence. Model listing revision, owner, review outcome and lifecycle separately from `products`; do not copy order addresses into a listing. Draft → submitted → approved → published; request changes or reject with a reason. Material edits return to review. Withdrawal, expiry or takedown removes discovery and stops new enquiries, including by direct link. Sort by category and recency, not payment. A signed-in enquirer sends one bounded enquiry; owner can accept/decline contact using an approved consent flow. Public listing detail contains no personal contact by default. Reports go to a staffed queue.

**Acceptance scenarios**
- M1: A draft and a rejected revision are absent from search, counts and public detail. The owner cannot approve their own listing. An expired listing cannot accept an enquiry even if a worker slept through expiry.
- M2: In village B, a reviewer assigned only to A cannot publish B’s listing. A second seller cannot withdraw the first seller’s offer. Retrying an enquiry creates one request visible only to the parties and explicitly authorized case handlers.
- M3: Reading or enquiring produces no order, stock reservation or commission. A removed listing disappears from results; a reason-coded action and an appeal path remain.

**Pending:** who may list, permitted categories and service areas, prohibited goods (including medicines), review staffing, audience, consented contact mechanism, enquiry retention and consumer liability. Without a contact policy, trial discovery only, without enquiries.

## Jobs and services — opportunities without an applicant directory

**Need.** Distinguish an employer advertising work from a provider offering a service. A resident should know who offers what, where, for what pay or price, and how to express interest without exposing a phone number publicly.

**Requirements and design.** Use separate job and service forms. Jobs need duties, employer, work area, pay basis, schedule and closing date. Services need provider, work description, service area, indicative fee/basis and availability. Reject prohibited categories and misleading fees; review before publication. Keep a private expression of interest linked to one listing and one resident, with sent, withdrawn, declined or acknowledged states. Acknowledgment is not a hiring decision or booking. No CV uploads, bulk candidate search, applicant fees, background checks, automated matching, home addresses or employment guarantees in the first proposal. Reuse public discovery conventions, not a shared public applicant model.

**Acceptance scenarios**
- J1: Missing pay basis prevents job submission; a service cannot masquerade as a job to bypass required fields. An expired or suspended offer is unavailable for new interest even through a saved link.
- J2: A resident retries after a timeout and sees one interest record. Only its recipient and sender see the permitted details; a different employer, village reviewer or agent cannot enumerate applicants. Withdrawal prevents further contact through that record.
- J3: A resident can report a fraudulent fee request without exposing the reporter to the advertiser. A takedown removes the listing from both language views; no booking, commission or payment is recorded.

**Pending:** eligibility and adult-access policy, employment and discrimination review, prohibited/high-risk services, recruitment fraud handling, advertiser verification, response rights and retention. Do not enable application submission until staffed escalation and withdrawal work.

## CRM — seller follow-up by permission

**Need.** A customer asks one shop to follow up about a specific request. Fulfilling an order does not grant this permission. Start with a private follow-up list rather than a village-wide contact book.

**Requirements and design.** Customer grants a named seller a stated purpose, permitted channel and duration; record policy version, time, grant and withdrawal. Keep a seller-scoped customer reference and task (owner, purpose, due date, open/completed/cancelled), not an imported phone list. Show only minimum fields for the task. Check permission at task creation, read and contact time. Withdrawal/expiry disables contact immediately, cancels outstanding work and triggers documented purge or purpose-limited retention. Manual task list first; no campaign sends, address-book sync, lead scoring, demographic profiling or spreadsheet exports. CRM must not delete or rewrite a legally retained order.

**Acceptance scenarios**
- C1: A delivered order without separate consent creates zero CRM contacts. Seller B cannot search or count seller A’s grants even when both sold to the same customer.
- C2: After the customer withdraws on Android, an open web task cannot initiate contact; it shows cancelled on refresh. A stale retry cannot revive consent. Audit contains a reference and reason, not the contact value.
- C3: On account deletion, follow-up stops immediately; purge and restore-replay tests show the contact does not reappear. Any retained transaction remains isolated from CRM.

**Pending:** whether customers actually need follow-up, lawful purpose, consent copy and Telugu review, channels, deletion window, seller access to identifiers and grievance ownership. No automated messages or cross-seller identity matching.

## Inventory — quantities behind the seller’s availability switch

**Need.** Before changing approved ordering, measure how often sellers reject placed orders for lack of stock. If material, trial counted stock for one shop and unit at a time. Decide whether untracked products remain availability-only.

**Requirements and design.** Proposed seller ledger by shop, product and sellable unit, with opening balance and reasoned receipt, adjustment, reserve, release and fulfil entries. Keep price/commission snapshots on the order. Candidate policy: reserve atomically **on seller acceptance**, not when the customer merely requests; state clearly that placed requests do not guarantee stock. Available = on hand minus reserved. Delivery reduces both on hand and reserved by the delivered quantity; a placed-order cancellation or rejection has nothing to release. No implicit new cancellation state after acceptance: agree a failed-delivery/release policy before enabling reservations. Do not silently change pack size, substitute items, support fractional units or pool stock across shops.

**Acceptance scenarios**
- I1: Two accepts race for the last unit; one commits. The other gets a stock conflict and stays placed without partial reservation, including on multi-item orders. No negative available balance.
- I2: Repeat an acknowledged delivery after a network timeout: exactly one decrement, one collection and one commission. A customer cancellation before acceptance changes no balance. Seller adjustments cannot reduce on hand below reserved.
- I3: The seller can reconcile a product balance to its movements. Another seller or delivery agent cannot read the ledger or submit an adjustment. Suspension stops writes without discarding history.

**Pending:** reservation timing, stock count accuracy, exception authority for lost/failed deliveries, reversal policy, units, reconciliation responsibility and rollout for existing open orders. Prefer a read-only shadow reconciliation with synthetic orders before making stock authoritative.

## Help Desk — private requests with accountable handoff

**Need.** A resident or partner needs a reference and status for a problem, not a public post. Keep the existing support/appeal contact available while this is only a proposal. Not an emergency channel, live chat, or a guarantee of response time.

**Requirements and design.** A signed-in requester chooses account, order, listing or general help, describes the issue and may reference a resource they can currently access. Issue an opaque reference. New → assigned → waiting for requester / in progress → resolved → closed; propose requester reopening within a policy window. Store requester-visible replies separately from staff-only notes; validate access again on handoff and on each read. Routing uses category and minimum scope, not selected village alone. Link to moderation/appeal or commerce via an authorized referral and minimum identifiers; support does not decide appeals or alter payments. Text only initially; discourage sensitive details. Provide a separate documented route for signed-out/deleted users. Notifications are opt-in, generic and best effort.

**Acceptance scenarios**
- H1: Duplicate ticket submission returns the same reference. Switching villages or guessing a reference does not reveal another requester’s status. An unrelated order cannot be attached or confirmed to exist.
- H2: On reassignment the old handler loses access on the next read. Requester views and notifications never include private notes, reporter identity or order contact fields. The audit records who transferred the case and why.
- H3: A requester sees a reason for resolution and can challenge it by the agreed route. A sleeping worker does not mark a ticket resolved or promise a deadline. Deletion removes ordinary ticket content per policy; documented holds are restricted and expire.

**Pending:** named queue owners, coverage and escalation hours, appeal independence, grievance officer/legal timelines, supported languages, retention and abuse caps. Do not open intake without someone assigned to respond.

## Implementation boundary if a slice is approved

Keep one .NET modular monolith, PostgreSQL database, DbContext and migration authority. Commerce remains authoritative for orders, payments recorded and commission. Inventory changes tied to an order transition must commit in the same transaction via an explicit module service. Do not dual-write from clients. For listings, CRM and cases, decide ownership and schema in the slice design before creating anything. No generic listing engine, shared customer warehouse, external CRM, ticketing SaaS or new broker assumed. Administrative and moderation decisions commit with audit; external notifications use the transactional outbox with bounded, repeat-safe processing while awake.

Review `/api/v1` DTO allowlists, size limits, pagination, Problem Details, idempotency and version conflicts in OpenAPI; generate the shared client. Use server-derived IDs for the actor. Validate sensitive fields at read time; segregate caches by session/scope and clear on logout. Limit local storage to secure auth, bounded recent cache and explicit drafts; avoid caching applicant details, support bodies and CRM contact data. Require explicit media policy and private quarantine/validation before adding attachments. Review retention by field, restore-time deletion, subprocessors and cross-border handling before using personal data.

## Release evidence for each proposed slice

Copy this matrix into each approved task set. Empty evidence means **untested**. Run each journey with synthetic identities, two villages, two shops and distinct staff; use real PostgreSQL for scope and concurrency assertions. The Next.js console may be web-only; if an admin action appears in Expo, verify the same API denial on every platform.

| Check | Desktop web | Mobile web | Installed Android APK |
|---|---|---|---|
| Main journey against named API; result visible after fresh sign-in | — | — | — |
| English and Telugu, wrapping, prices/units/dates and human translation check | — | — | — |
| Loading, empty, error and actionable retry | — | — | — |
| Slow, offline, timeout after commit; retry without duplicate or false success | — | — | — |
| Signed out, signed in, wrong owner/role/scope, suspended and revoked | — | — | — |
| Labels, 44×44 targets, focus order, contrast and screen reader (TalkBack on Android) | — | — | — |

Attach redacted test results, not customer data. Record APK build run/versionCode/signing certificate hash, then installation/launch model and OS, then per-row on-device result and backend URL separately. For each proposal, obtain owner approval of requirements, design, tasks, access tests, accessibility, cost and external dependencies before scheduling implementation. Failure of scope isolation, deletion, staffing, legal review or the ₹0 stop controls blocks the affected trial.

## After the first experiments (proposed, not approved)

- **Storefronts:** a shop profile and storefront are projections over `commerce.sellers` and its catalog. A listing that is orderable references that same product, unit and availability; no second SKU or cart. Evaluate pickup separately from assigned-agent delivery. Validate/re-encode images in private quarantine or keep text only.
- **Jobs and services:** evaluate optional applicant-managed skills, experience and availability, private per application. Employer views show only applications to their listings; do not build a searchable worker directory by default. Separate applications (submitted → acknowledged → declined/withdrawn) from service enquiries and later bookings.
- **CRM:** model a lead as one customer-initiated enquiry for one business, with assigned operator, next action, due date and a new/qualified/converted/closed state. Link conversion to an authorized order or service record; do not duplicate Identity users or the orders table. Scope notes, search, repeat-customer counts and complaint links to the same business and purpose. Start with a due list, not automated outbound reminders. Accept when two businesses serving one person cannot read each other's notes, leads or counts.
- **Inventory:** receipts can reference a private supplier and purchase-order line; accept partial receipts once by receipt ID. Keep cost prices private. Separate damaged/expired units from saleable stock. A return increases saleable stock only after inspection, otherwise move it to damaged; never infer a payment refund. Start with on-hand, reserved, available and a low-stock list; decide lot expiry, supplier terms and a valuation policy before reporting cost-based inventory value.
- **Help Desk:** route a business order case to the owning seller; route platform account/app issues to platform support; route village information enquiries only to that village's assignee. Link to a moderation case by restricted reference, never by copying private evidence into a seller ticket. Priority is for triage, not an emergency promise. Every escalation across queues requires a reason and redaction. A CRM complaint summary may link to an authorized business ticket; withdrawal of access must also remove the summary. OorSabha is not a government grievance service.
