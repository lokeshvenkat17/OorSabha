// Run against a local, disposable HTTPS API serving the export. Staff responses below are simulated.
// PLAYWRIGHT_MODULE may point at an installed playwright-core entrypoint. CHROME_BIN is optional.
import assert from 'node:assert/strict';
import { randomUUID, randomInt } from 'node:crypto';
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || 'playwright-core');
const url = new URL(process.env.PANEL_ORIGIN || 'https://localhost:45891');
assert(url.protocol === 'https:' && ['localhost', '127.0.0.1'].includes(url.hostname));
const browser = await chromium.launch({ executablePath: process.env.CHROME_BIN });
try {
  for (const [width, height] of [
    [1280, 800],
    [360, 800],
  ]) {
    const ctx = await browser.newContext({ viewport: { width, height }, ignoreHTTPSErrors: true });
    const p = await ctx.newPage();
    p.setDefaultTimeout(5000);
    await p.clock.install();
    await p.goto(`${url.origin}/admin/`);
    await p.getByText('You are signed out.', { exact: true }).waitFor();
    assert.equal(await p.getByRole('heading', { name: 'Village Admin assignments' }).count(), 0);
    const villageId = randomUUID(),
      people = ['Synthetic Alpha', 'Synthetic Beta'].map((displayName) => ({
        userId: randomUUID(),
        displayName,
      }));
    let staff = false,
      roster = [],
      history = [],
      attempts = [],
      mode = 'replay',
      receipt,
      failures = [];
    const pageOf = (items) => ({ items, page: { hasMore: false, nextCursor: null } });
    const tag = () => `"${villageId}:${history.length}"`;
    const village = {
      id: villageId,
      displayName: 'Synthetic Village',
      officialCode: 'TEST',
      district: { displayName: 'Synthetic District' },
      subdistrict: { displayName: 'Synthetic Mandal' },
    };
    await p.route(`${url.origin}/api/v1/**`, async (route) => {
      try {
        const req = route.request(),
          u = new URL(req.url()),
          path = u.pathname;
        const reply = (json, status = 200, headers = {}) =>
          route.fulfill({ status, json, headers });
        if (path.endsWith('/csrf')) return route.continue(); // actual CSRF context on the disposable API
        if (req.method() === 'POST') {
          assert.equal(req.headers()['x-staff-request'], '1');
          assert(req.headers()['x-csrf-token']);
        }
        if (path.endsWith('/login')) {
          staff = true;
          return route.fulfill({ status: 204 });
        }
        if (path.endsWith('/logout')) {
          staff = false;
          return route.fulfill({ status: 204 });
        }
        if (path.endsWith('/admin/me'))
          return staff ? reply({ role: 'PlatformAdmin', name: 'synthetic-staff' }) : reply({}, 401);
        if (path.endsWith('/search')) return reply(pageOf([village]));
        if (path.includes(`/admin/villages/${villageId}/admins`)) {
          assert(staff);
          if (path.endsWith('/eligible')) {
            assert.equal(u.searchParams.get('q'), 'Sy');
            return reply(people.filter((x) => !roster.includes(x)));
          }
          if (path.endsWith('/history')) return reply(pageOf(history));
          if (path.endsWith('/admins')) return reply(pageOf(roster), 200, { ETag: tag() });
          assert(path.endsWith('/changes'));
          const body = req.postDataJSON(),
            key = req.headers()['idempotency-key'],
            etag = req.headers()['if-match'];
          assert.match(key, /^[a-f0-9-]{36}$/);
          const prev = attempts.find((a) => a.key === key);
          const next = { key, etag, body };
          if (prev) assert.deepEqual(next, prev);
          else assert.equal(etag, tag());
          attempts.push(next);
          if (mode === 'replayed') {
            assert(prev);
            mode = 'stale';
            return reply(receipt);
          }
          if (mode === 'stale') {
            assert(!prev);
            mode = 'step-up';
            return reply({ code: 'version_mismatch' }, 412);
          }
          if (mode === 'step-up') {
            assert(!prev);
            mode = 'after-step-up';
            return reply({ code: 'recent_auth_required' }, 403);
          }
          if (mode === 'after-step-up') {
            assert(prev);
            mode = 'normal';
          }
          roster = roster.filter((x) => x.userId !== body.removed);
          if (body.added) roster.push(people.find((x) => x.userId === body.added));
          receipt = {
            ...body,
            version: history.length + 1,
            actor: 'synthetic-staff',
            at: new Date().toISOString(),
            correlationId: randomUUID(),
          };
          history.unshift(receipt);
          if (mode === 'replay') {
            mode = 'replayed';
            return route.abort('failed');
          }
          return reply(receipt);
        }
        return route.continue();
      } catch (err) {
        failures.push(err);
        await route.abort();
      }
    });
    const button = (name) => p.getByRole('button', { name, exact: true });
    async function login() {
      await p.getByLabel('Staff name').fill('synthetic-staff');
      await p.getByLabel('Password', { exact: true }).fill(randomUUID());
      await p.getByLabel('Authenticator code (6 digits)').fill(String(randomInt(100000, 1000000)));
      await button('Sign in').click();
      await p.getByText('synthetic-staff', { exact: true }).first().waitFor();
    }
    await button('Staff sign-in').click();
    await login();
    await p.getByRole('searchbox').fill('Sy');
    await button('Search').click();
    await p.getByRole('button', { name: /Choose village:/ }).click();
    async function prepare(action, reason) {
      await p.getByRole('combobox', { name: 'Action', exact: true }).selectOption(action);
      if (action !== 'grant')
        await p
          .getByRole('combobox', { name: 'Outgoing Village Admin', exact: true })
          .selectOption(roster[0].userId);
      if (action !== 'revoke') {
        await p.getByRole('searchbox').fill('Sy');
        await button('Search').click();
        await p
          .getByRole('combobox', { name: 'Incoming resident', exact: true })
          .selectOption(people[action === 'grant' ? 0 : 1].userId);
      }
      await p.getByLabel('Reason ticket').fill(reason);
      await button('Submit change').click();
    }
    await prepare('grant', 'TEST-GRANT');
    await p.getByText(/Outcome unknown/).waitFor();
    await button('Retry this exact change').click();
    await p.locator('ol').getByText('Grant · TEST-GRANT', { exact: true }).waitFor();
    await prepare('replace', 'TEST-STALE');
    await p.getByText(/eligibility changed/).waitFor();
    await prepare('replace', 'TEST-REPLACE');
    await login();
    await button('Retry this exact change').click();
    await p.locator('ol').getByText('Replace · TEST-REPLACE', { exact: true }).waitFor();
    await p.clock.fastForward(301_000);
    const before = attempts.length;
    await prepare('revoke', 'TEST-REVOKE');
    await p.getByLabel('Staff name').waitFor();
    assert.equal(attempts.length, before);
    await login();
    await button('Retry this exact change').click();
    await p.locator('ol').getByText('Revoke · TEST-REVOKE', { exact: true }).waitFor();
    assert.equal(roster.length, 0);
    assert.equal(history.length, 3);
    assert.equal(attempts.length, 6);
    assert.deepEqual(failures, []);
    for (const lang of ['en', 'te']) {
      await p.locator('header select').selectOption(lang);
      await p.waitForFunction((l) => document.documentElement.lang === l, lang);
      assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
      assert.equal(await p.getByText('TEST-REVOKE', { exact: false }).count(), 1);
    }
    console.log(
      `${width}x${height}: real HTTPS signed-out gate; simulated grant, lost receipt/replay, 412/review, 403/reauth, replace, five-minute client gate, revoke, history; English/Telugu fit.`,
    );
    await ctx.close();
  }
} finally {
  await browser.close();
}
