// Run after building the admin and Expo web exports. All requests are intercepted, including assets.
import assert from 'node:assert/strict';
import { randomUUID, randomInt } from 'node:crypto';
import { fileURLToPath } from 'node:url';
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || 'playwright-core');
const browser = await chromium.launch({ executablePath: process.env.CHROME_BIN });
const origin = 'https://workspace.invalid';
async function isolated(width, handler) {
  const ctx = await browser.newContext({
    viewport: { width, height: 800 },
    serviceWorkers: 'block',
  });
  const errors = [];
  await ctx.route('**/*', async (r) => {
    const url = new URL(r.request().url());
    try {
      assert.equal(url.origin, origin);
      if (url.pathname.startsWith('/api/'))
        return await handler(r, url.pathname.slice('/api/v1'.length));
      const admin = url.pathname.startsWith('/admin/');
      const root = new URL(admin ? '../out/' : '../../mobile/dist/', import.meta.url);
      const asset =
        url.pathname === '/directory' || url.pathname === '/admin/'
          ? 'index.html'
          : url.pathname.slice(admin ? 7 : 1);
      const file = new URL(asset, root);
      assert(file.href.startsWith(root.href));
      return await r.fulfill({ path: fileURLToPath(file) });
    } catch (e) {
      errors.push(e);
      await r.abort();
    }
  });
  const p = await ctx.newPage();
  p.setDefaultTimeout(6500);
  p.on('pageerror', (e) => errors.push(e));
  return {
    p,
    ctx,
    finish: async () => {
      await ctx.close();
      assert.deepEqual(errors, []);
    },
  };
}
async function staff(width) {
  const id = randomUUID(),
    csrf = randomUUID();
  let role = null,
    resident = false,
    mode = 'ok',
    writes = 0,
    logins = 0,
    listed = 0;
  let view = { villageId: id, description: '', version: 0 };
  const tag = () => `"opaque-${view.version}"`;
  const { p, finish } = await isolated(width, async (r, path) => {
    const req = r.request(),
      json = (data, status = 200, headers = {}) => r.fulfill({ json: data, status, headers });
    if (path === '/auth/csrf') return json({ csrfToken: csrf });
    if (req.method() !== 'GET') {
      assert.equal(req.headers()['x-staff-request'], '1');
      assert.equal(req.headers()['x-csrf-token'], csrf);
    }
    if (path === '/admin/me') return role ? json({ name: 'synthetic', role }) : json({}, 401);
    if (path === '/me') return resident ? json({ id: randomUUID() }) : json({}, 401);
    if (path === '/admin/workspace/login') {
      role = 'VillageAdmin';
      logins++;
      return r.fulfill({ status: 204 });
    }
    if (path === '/admin/workspace/villages') {
      assert.equal(role, 'VillageAdmin');
      listed++;
      return json([{ villageId: id, nameEn: 'Synthetic village', nameLocal: null }]);
    }
    assert.equal(path, `/admin/workspace/villages/${id}/description`);
    assert.equal(role, 'VillageAdmin');
    if (req.method() === 'GET') return json(view, 200, { ETag: tag() });
    assert.equal(req.method(), 'PUT');
    assert.equal(req.headers()['if-match'], tag());
    writes++;
    assert.deepEqual(req.postDataJSON(), { description: 'Edited public text', reason: 'TEST-1' });
    if (mode === 'stale') {
      view = { ...view, version: 1, description: 'Concurrent version' };
      return json({}, 412);
    }
    if (mode === 'reauth') return json({ code: 'recent_auth_required' }, 403);
    if (mode === 'revoke') {
      role = null;
      return json({}, 401);
    }
    view = { ...view, version: view.version + 1, description: req.postDataJSON().description };
    return mode === 'lost' ? r.abort() : json(view, 200, { ETag: tag() });
  });
  await p.clock.install();
  await p.goto(origin + '/admin/');
  const btn = (name) => p.getByRole('button', { name, exact: true });
  const save = btn('Save description');
  await p.getByText('You are signed out.').waitFor();
  resident = true;
  await btn('Check access again').click();
  await p.getByText(/Only the resident session/).waitFor();
  assert.equal(listed, 0);
  role = 'PlatformAdmin';
  await btn('Check access again').click();
  await p.getByRole('heading', { name: 'Village Admin assignments' }).waitFor();
  assert.equal(listed, 0);
  role = null;
  await btn('Check access again').click();
  await btn('Staff sign-in').click();
  await p.getByLabel('Staff sign-in type').selectOption('village');
  async function login() {
    await p.getByLabel('Staff name').fill('synthetic');
    await p.getByLabel('Password', { exact: true }).fill(randomUUID());
    await p.getByLabel('Authenticator code (6 digits)').fill(String(randomInt(100000, 1000000)));
    await btn('Sign in').click();
  }
  await login();
  const picker = p.getByLabel('Choose an assigned village', { exact: true });
  await picker.selectOption(id);
  assert.equal(await picker.locator('option').count(), 2);
  const text = p.getByLabel('Public village description', { exact: true }),
    ticket = p.getByLabel('Reason ticket');
  async function edit() {
    await text.fill('Edited public text');
    await ticket.fill('TEST-1');
  }
  await edit();
  mode = 'stale';
  await save.click();
  await p.getByText(/This copy is outdated/).waitFor();
  assert(await save.isDisabled());
  await btn('Reload from server').click();
  await p.waitForFunction(() => document.querySelector('textarea')?.value === 'Concurrent version');
  await edit();
  mode = 'reauth';
  await save.click();
  await login();
  mode = 'ok';
  await save.click();
  await p.locator('ol').getByText('Version 2').waitFor();
  assert.equal(logins, 2);
  // Next edit: refresh from a different concurrent version, then simulate a lost response.
  view = { ...view, description: 'Another version', version: 3 };
  await picker.selectOption('');
  await picker.selectOption(id);
  await edit();
  mode = 'lost';
  await save.click();
  await p.getByText(/Save outcome unknown/).waitFor();
  assert(await save.isDisabled());
  await btn('Reload from server').click();
  await p.waitForFunction(() => document.querySelector('textarea')?.value === 'Edited public text');
  assert.equal(writes, 4);
  await p.locator('header select').selectOption('te');
  await p.getByRole('heading', { name: 'మీకు కేటాయించిన గ్రామాలు' }).waitFor();
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  assert(await p.getByRole('button', { name: 'వివరణను సేవ్ చేయండి' }).isDisabled());
  await p.locator('header select').selectOption('en');
  view = { ...view, description: 'Before revocation' };
  await picker.selectOption('');
  await picker.selectOption(id);
  await edit();
  await p.clock.fastForward(301000);
  const before = writes;
  await save.click();
  await p.getByLabel('Staff name').waitFor();
  assert.equal(writes, before);
  await login();
  mode = 'revoke';
  await save.click();
  await p.getByText(/Only the resident session/).waitFor();
  assert.equal(await p.locator('textarea').count(), 0);
  await finish();
  console.log(
    `PASS staff ${width}x800: role gates, assigned-only picker, stale/reload, server and five-minute client step-up, explicit save, confirmed version, lost response, revocation, Telugu layout.`,
  );
}
async function directory(width, language) {
  const id = randomUUID(),
    name = {
      officialName: 'Synthetic village',
      displayName: 'Synthetic village',
      nameLanguage: 'en',
    };
  const original = 'Original public paragraph <b>as written</b>';
  let reads = 0;
  const { p, ctx, finish } = await isolated(width, async (r, path) => {
    if (path === '/me' || path === '/auth/web/refresh') return r.fulfill({ status: 401, json: {} });
    if (path === '/auth/csrf') return r.fulfill({ json: { csrfToken: randomUUID() } });
    if (path === `/villages/${id}`)
      return r.fulfill({ json: { id, ...name, state: name, district: name, subdistrict: name } });
    assert.equal(path, `/villages/${id}/description`);
    assert.equal(r.request().method(), 'GET');
    reads++;
    if (reads === 1) return r.abort('internetdisconnected');
    return r.fulfill({
      json: { villageId: id, description: reads === 2 ? original : '', version: reads },
    });
  });
  await ctx.addInitScript(
    ({ id, language }) =>
      localStorage.setItem(
        'villora.demo.v1',
        JSON.stringify({ version: 2, language, onboarded: true, villageId: id }),
      ),
    { id, language },
  );
  await p.goto(origin + '/directory');
  const retry = p.getByRole('button', {
    name: language === 'en' ? 'Try again' : 'మళ్లీ ప్రయత్నించండి',
    exact: true,
  });
  await retry.click();
  await p.getByText(original, { exact: true }).waitFor();
  assert.equal(await p.locator('b').getByText('as written').count(), 0);
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await p.reload();
  await p
    .getByText(
      language === 'en' ? 'No public description has been added yet.' : 'ఈ గ్రామానికి ఇంకా వివరణ జోడించలేదు.',
    )
    .waitFor();
  await finish();
  console.log(
    `PASS resident ${width}x800 ${language}: failed public read, retry, original-language plain text, empty response.`,
  );
}
try {
  for (const width of [1280, 360]) {
    await staff(width);
    for (const lang of ['en', 'te']) await directory(width, lang);
  }
} finally {
  await browser.close();
}
