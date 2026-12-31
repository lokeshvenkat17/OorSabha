# Authenticated commerce verification — 2026-12-31 UTC

Local macOS arm64, Chrome 159, PostgreSQL 19.0 (Homebrew), application revision `fc23ae9`. The current resident web export and Development API shared `http://localhost:5080`. The API used a disposable copy of the local database and separately enrolled synthetic customer, seller and delivery-agent identities. No cloud, SMS or real payment was involved.

| Browser check | Desktop web | Mobile web (Chrome emulation) |
| --- | --- | --- |
| `connected-flow.mjs`: checkout, seller acceptance, agent claim and simulated in-person UPI collection | 15/15 at 1366×900 | 15/15 at 400×860 |
| `sign-in-flow.mjs`: invalid number, wrong code, successful sign-in, cookies hidden from JS, reload and sign-out | 10/10 at 1280×860 | 10/10 at 400×860 |

The delivery address was hidden before claim and visible afterward. Commerce ran in English; the connected smoke also checked Telugu Home. No installed Android APK or full Telugu checkout was tested.

**Settlement.** The copy started with one older delivered order and no open orders. For the two new orders, `commerce.order_events` contained two of each transition: `placed`, `accepted`, `out_for_delivery`, `delivered`. Each order recorded ₹160 subtotal, ₹160 collected by UPI, 500 basis points and ₹8 commission. The following read-only check returned `2 | 32000 | 32000 | 1600` (count, then paise):

```sql
SELECT count(*), sum(subtotal_paise), sum(collected_paise), sum(commission_paise)
FROM commerce.orders
WHERE status = 'delivered' AND payment_method = 'upi' AND commission_basis_points = 500
  AND delivered_at >= TIMESTAMPTZ '2026-12-31 00:00:00Z'
  AND delivered_at <  TIMESTAMPTZ '2027-01-01 00:00:00Z';
```

**Regression found during verification (now fixed).** `commerce report --since 2026-12-31 --until 2027-01-01` failed before producing CSV. EF Core could not translate `OrderBy(l => l.ShopName)` after the grouped `CommissionLine` projection in `services/api/src/Villora.Modules.Commerce/Application/CommerceService.cs:406–419`. The totals above verify stored commission only.

**Renewal and authorization.** Five PostgreSQL integration tests passed, zero skipped: `DailyNeedsTests` (three), `Refresh_rotates_keys_and_reusing_an_old_refresh_key_ends_the_session`, and `Browser_sessions_use_httponly_cookies_and_require_csrf_and_same_origin`. The renewal test checked the replacement access key works, the old one fails and refresh-key reuse ends the session. Commerce tests checked anonymous orders (401), wrong roles (403), and out-of-scope seller and agent actions (404). Reload persistence was checked separately in the browser.

The temporary database, local screenshots and browser profiles were removed. No API or Chrome debugging listener remained on ports 5080, 9335 or 9336. The pre-existing PostgreSQL service was left running; the original database retained its single order.

After ordering the grouped SQL rows before projecting the report DTO, the operator command ran against the retained local preview and returned `TOTAL,1,160.00,8.00`. The PostgreSQL lifecycle test now executes this same report query and checks seller totals and the exclusive upper date boundary.
