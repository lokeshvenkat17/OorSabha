import assert from 'node:assert/strict';
import { randomUUID, randomInt } from 'node:crypto';
import { browser, isolated, origin } from './isolated-browser.mjs';

async function run(width) {
  const villageId = randomUUID(),
    csrf = randomUUID();
  let role = 'VillageAdmin',
    mode = 'ok',
    writes = 0,
    listReads = 0;
  let view = { villageId, nameEn: 'Synthetic village', lgdCode: '123', state: 'draft', version: 0 };
  let tag = `"${randomUUID()}"`;
  const { p, finish } = await isolated(width, async (route, path) => {
    const req = route.request(),
      json = (json, status = 200, headers = {}) => route.fulfill({ json, status, headers });
    if (path === '/admin/me') return json({ role, name: 'test-staff' });
    if (path === '/admin/workspace/villages') return json([]);
    if (path === '/auth/csrf') return json({ csrfToken: csrf });
    assert.equal(role, 'PlatformAdmin');
    if (req.method() !== 'GET') {
      assert.equal(req.headers()['x-csrf-token'], csrf);
      assert.equal(req.headers()['x-staff-request'], '1');
    }
    if (path === '/admin/login') return route.fulfill({ status: 204 });
    if (path === '/admin/communities') {
      listReads++;
      return json(listReads === 1 ? [] : [view]);
    }
    assert.equal(path, `/admin/communities/${villageId}`);
    if (req.method() === 'GET') return json(view, 200, { ETag: tag });
    assert.equal(req.method(), 'PUT');
    assert.equal(req.headers()['if-match'], tag);
    const body = req.postDataJSON();
    assert.deepEqual(body, { state: body.state, reason: 'TICKET-2' });
    writes++;
    if (mode === 'reauth') return json({ code: 'recent_auth_required' }, 403);
    tag = `"${randomUUID()}"`;
    if (mode === 'stale') return json({ code: 'version_mismatch' }, 412);
    view = { ...view, version: view.version + 1, state: body.state };
    return mode === 'lost' ? route.abort() : json(view, 200, { ETag: tag });
  });
  const btn = (name) => p.getByRole('button', { name, exact: true });
  const box = (name) => p.getByRole('combobox', { name, exact: true });
  async function login() {
    await p.getByLabel('Staff name').fill('test-staff');
    await p.getByLabel('Password', { exact: true }).fill(randomUUID());
    await p.getByLabel('Authenticator code (6 digits)').fill(String(randomInt(100000, 1000000)));
    await btn('Sign in').click();
    await btn('Sign in').waitFor({ state: 'hidden' });
  }
  async function review(state) {
    await box('New state').selectOption(state);
    await p.getByLabel('Reason ticket').fill('TICKET-2');
    await btn('Review change').click();
  }
  const current = (state) => p.getByText(`Current state: ${state}`, { exact: true }).waitFor();
  await p.goto(origin + '/admin/');
  await p.getByText('test-staff', { exact: true }).waitFor();
  assert.equal(await btn('Manage communities').count(), 0);
  assert.equal(listReads, 0);
  role = 'PlatformAdmin';
  await btn('Check access again').click();
  await btn('Manage communities').click();
  await p.getByText('No approved communities are available.').waitFor();
  await btn('Reload communities').click();
  await box('Choose a community').selectOption({ label: 'Synthetic village (LGD 123)' });
  await current('Draft');
  assert.deepEqual(await box('New state').locator('option').allTextContents(), [
    'Select a state',
    'Active, unpublished',
  ]);
  await box('New state').selectOption('active-unpublished');
  await p.getByLabel('Reason ticket').fill('invalid reason');
  assert(await btn('Review change').isDisabled());
  await review('active-unpublished');
  await login();
  assert.equal(writes, 0);
  await btn('Review change').click();
  await btn('Cancel review').click();
  assert.equal(writes, 0);
  await btn('Review change').click();
  await btn('Confirm community change').click();
  await current('Active, unpublished');
  mode = 'stale';
  await review('active-public');
  await btn('Confirm community change').click();
  await p.getByText(/The village or its state changed/).waitFor();
  await current('Active, unpublished');
  assert(await btn('Review change').isDisabled());
  mode = 'reauth';
  await review('active-public');
  await btn('Confirm community change').click();
  await login();
  assert.equal(writes, 3);
  mode = 'ok';
  await review('active-public');
  await btn('Confirm community change').click();
  await current('Active, public');
  await review('suspended');
  await p.locator('header select').selectOption('te');
  await p.getByRole('heading', { name: /మార్పును సమీక్షించండి: Synthetic village/ }).waitFor();
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  assert(!(await p.locator('body').innerText()).includes(villageId));
  mode = 'lost';
  await btn('కమ్యూనిటీ మార్పును నిర్ధారించండి').click();
  await p.getByText(/మార్పు జరిగిందో లేదో తెలియదు/).waitFor();
  await p.locator('header select').selectOption('en');
  await current('Suspended');
  assert.equal(writes, 5);
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  assert.deepEqual(await box('New state').locator('option').allTextContents(), [
    'Select a state',
    'Active, unpublished',
  ]);
  await finish();
  console.log(
    `PASS ${width}x800: role gate, activation, publication, suspension, two-step review, fresh auth, CSRF, If-Match, lost response, bilingual layout`,
  );
}
try {
  for (const width of [1280, 360]) await run(width);
} finally {
  await browser.close();
}
