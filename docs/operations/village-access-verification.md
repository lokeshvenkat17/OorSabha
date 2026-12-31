# Phase 1 village access: local browser rehearsal

## After the checkout fix · 2026-12-31 UTC

The loopback Development API served the revised `apps/mobile/dist` export on port 5187. The served index matched the local export (SHA-256 `67cfca01e95f1587f0ebad591b9810647caada3c63e12277d192a3dd420804c2`). Only the private rehearsal’s marker-matched, local PostgreSQL database was used. No SMS or actual payment occurred.

- **Connected flow: 15/15**, headless Chrome, 400×860 mobile web emulation. A newly enrolled first-time customer selected Narayanavanam (Ct) as a guest, added milk ×1 and rice ×2, signed in at checkout, and placed the ₹160 order without choosing a community village or rebuilding the cart. Order history opened. The seller accepted; the agent claimed the delivery and recorded UPI collection. The script also checked Telugu Home.
- **Read-only database check:** that delivered order contained milk ×1 and Sona Masoori rice ×2, delivery LGD **596289**, collection **16,000 paise**, commission **800 paise**, and events `placed → accepted → out_for_delivery → delivered`. Its customer had **no** `community.village_preferences` or `community.residents` row.
- **Restoration:** `village-restoration.mjs` with `FIRST_CHECKOUT=1` passed on desktop (1280×900) and in a fresh mobile profile (400×860) using another first-time customer. Leaving checkout via `/` still required explicit community selection. The fresh profile restored the account village without a picker; switching, reload, ordering and restoration of each profile’s own guest state passed. This run placed two additional synthetic orders.
- **Repeatability:** set `SHOP_NAME` to the shop belonging to the configured seller. Earlier attempts selected another rehearsal shop: checkout worked, but the seller had no matching order to accept. Those orders were not reset or counted as delivered. The final run used the original connected-flow assertions. Private evidence directories: `checkout-lmjjbzce/shots` (connected) and `checkout-3m8g4_va/shots` (restoration), under the rehearsal archive.
- Mobile typecheck, lint and all 80 Jest tests passed, including the checkout handoff and account restoration tests. The API was stopped. No installed Android, TalkBack, full Telugu checkout or real-device result is claimed.

## Before the fix (historical evidence)


2026-12-31 UTC. Chrome 159.0.8154.113, against the resident web export and Development API on loopback port 5187. The working tree was based on `59a84bc`, with uncommitted Phase 1 changes. All sign-ins and orders used synthetic fixtures in the existing disposable database. No SMS, payment, hosted service or production database was used.

| Check (English UI) | Desktop Chrome, 1280×900 | Fresh mobile Chrome profile, 400×860 emulation |
| --- | --- | --- |
| Entry | Guest browsed Narayanavanam (Ct), built a cart and signed in at checkout. The first-time customer had to choose a resident village explicitly. | Same customer signed in, tapped **Continue to village** and reached Kasimmitta Home without a picker or a local guest choice. |
| Switch and reload | Switched from Narayanavanam (Ct) to Kasimmitta. Home’s switcher still named Kasimmitta after reloading from `/`. | Switched back to Narayanavanam (Ct). Home’s switcher still named it after reloading from `/`. |
| Checkout after switch | Built a cart in the changed village. The API confirmed the order; stored LGD code **596284**. | Built a cart after switching back. The API confirmed the order; stored LGD code **596289**. |
| Sign out, then Back (no reload) | Home returned to the device’s original Narayanavanam (Ct) choice with **Browsing** visible. | Welcome showed **Get started**. The signed-in account’s choice did not become a guest choice. |

**Database cross-check.** A read-only join of `commerce.orders.village_id` to `geo.revenue_villages.id`, grouped by customer and ordered by `placed_at`, returned `596284 → 596289` for the paired run. The interrupted state’s older delivered order was not counted. No records were reset or deleted.

**Earlier partial run.** A separate restoration tester passed desktop switch, reload, checkout and guest restoration. Its fresh mobile attempt timed out before the code-entry message; it had already signed in three times within the preceding hour. This is not a mobile pass for that identity. The paired results above are for the checkout customer. Both profiles used that same customer and waited at least 61 seconds between accepted challenge starts; the API limits were unchanged.

**Evidence and limits.** `apps/mobile/scripts/smoke/village-restoration.mjs` drives real browser clicks. `FIRST_CHECKOUT=1` requires a disposable customer without a saved preference; the run changes the preference and places two orders. Each profile captured Home before switching, Home after reload, order confirmation and the final guest screen (`customer-shots/{desktop,mobile}-village-{initial,switched,ordered,guest}.png` in the private rehearsal archive). All four tests in `villageContext.test.tsx` and `villagePreference.test.ts` passed. No app-code change was needed for the flows marked passed.

The first-time guest checkout led to the village picker, then Home. The successful order was built after switching villages; this does **not** establish uninterrupted guest-cart checkout. The seller/delivery lifecycle, Telugu flow, offline/retry, screen readers and installed Android were not tested in this rehearsal. No APK build, installation or device result is claimed.

The rehearsal API was stopped. Private configuration, browser profiles and evidence were moved together to an owner-only temporary directory outside the repository. The disposable database was retained; nothing was staged or committed.

## Delivery matrix

| Slice | Implemented | Web evidence | CI | APK build | Install / physical device | Hosted |
|---|---|---|---|---|---|---|
| Eligible account village, automatic resident relationship and switch | Shared Expo + API, additive `AddResidentVillageSelection` | Desktop and fresh mobile browser; see above | [Phase 1](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53023932317) | [Run 53024289898](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53024289898), versionCode 3, commit `a5b126e`, emulator API `http://10.0.2.2:5080` | Not installed or tested | Pending |
| Daily Needs through guest checkout | Shared Expo, unchanged Commerce model | Revised export: 15/15 mobile browser; previous desktop settlement run in [commerce evidence](commerce-verification.md) | Same Phase 1 CI | Same emulator build | Not installed or tested | Pending |
| Operations entry | Static Next app served under `/admin/`, caller-only session check; no staff endpoints | Export + static routing checks, not a staff workflow | [Operations CI](https://github.com/lokeshvenkat17/OorSabha/actions/runs/53024926304) including HTML, chunk and 404 checks | Web-specific | Not applicable | Pending |

Emulator build certificate SHA-256 (public): `fac61745dc0903786fb9ede62a962b399f7348f0bb6f899b8332667591033b9c`. This build is not the hosted privately signed release. Full Telugu selection/checkout, TalkBack, keyboard and offline device acceptance remain pending.
