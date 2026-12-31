// Static admin export only. All network traffic is intercepted; no live staff credentials.
import assert from 'node:assert/strict';
import { randomInt, randomUUID } from 'node:crypto';
import { browser, isolated, origin } from './isolated-browser.mjs';

async function run(width) {
  const village = randomUUID(),
    other = randomUUID(),
    csrf = randomUUID(),
    cursor = randomUUID();
  const now = new Date().toISOString();
  const make = (title) => ({
    id: randomUUID(),
    version: 2,
    status: 'submitted',
    source: 'resident-submission',
    fields: {
      title,
      body: '<b>Resident wording</b>',
      language: 'en',
      effectiveAt: now,
      expiresAt: null,
    },
    rejectionReason: null,
    createdAt: now,
  });
  const main = make('Water schedule'),
    second = make('Library hours');
  const rows = [main, second];
  let role = 'PlatformAdmin',
    mode = 'slow-read',
    reads = 0,
    counts = 0;
  const readGate = Promise.withResolvers(),
    writeGate = Promise.withResolvers();
  const writes = [];
  const page = (items, nextCursor = null) => ({
    items,
    page: { hasMore: !!nextCursor, nextCursor },
  });
  const { p, ctx, finish } = await isolated(width, async (route, path) => {
    const request = route.request();
    const json = (data, status = 200, headers = {}) =>
      route.fulfill({ status, json: data, headers });
    if (path === '/admin/me') return json({ role, name: 'test-staff' });
    if (path === '/auth/csrf') return json({ csrfToken: csrf });
    if (request.method() === 'POST') {
      assert.equal(request.headers()['x-csrf-token'], csrf);
      assert.equal(request.headers()['x-staff-request'], '1');
    }
    if (path === '/admin/workspace/login') return route.fulfill({ status: 204 });
    assert.equal(role, 'VillageAdmin');
    if (path === '/admin/workspace/villages')
      return json([
        { villageId: village, nameEn: 'Village A', nameLocal: 'గ్రామం అ' },
        { villageId: other, nameEn: 'Village B', nameLocal: 'గ్రామం ఆ' },
      ]);
    const [, id, resource] = path.match(/^\/admin\/workspace\/villages\/([^/]+)\/(.+)$/) ?? [];
    assert([village, other].includes(id));
    if (resource === 'description')
      return json({ villageId: id, description: '', version: 0 }, 200, { ETag: '"v0"' });
    if (resource === 'contacts') return json(page([]));
    const waiting = rows.filter((r) => ['submitted', 'approved'].includes(r.status));
    if (resource === 'announcements/count') {
      counts++;
      return json({ count: id === other ? 0 : waiting.length });
    }
    if (resource === 'announcements') {
      reads++;
      const params = new URL(request.url()).searchParams;
      assert.equal(params.get('limit'), '10');
      if (id === other) {
        assert.equal(params.get('cursor'), null);
        return json(page([]));
      }
      if (mode === 'slow-read') await readGate.promise;
      if (mode === 'read-error') return route.abort('internetdisconnected');
      if (mode === 'lost-scope') return json({ code: 'not_found' }, 404);
      if (params.has('cursor')) {
        assert.equal(params.get('cursor'), cursor);
        return json(page(waiting.slice(1)));
      }
      return json(page(waiting.slice(0, 1), waiting.length > 1 ? cursor : null));
    }
    const [, rowId, action] =
      resource.match(/^announcements\/([^/]+)\/(approve|reject|publish|archive)$/) ?? [];
    assert.equal(id, village);
    assert.equal(request.method(), 'POST');
    const row = rows.find((r) => r.id === rowId);
    assert(row);
    const expected = {
      approve: 'submitted',
      reject: 'submitted',
      publish: 'approved',
      archive: 'published',
    };
    assert.equal(row.status, expected[action]);
    assert.deepEqual(request.postDataJSON(), {
      expectedVersion: row.version,
      reason: action === 'reject' ? 'private-information' : 'CASE-1',
    });
    writes.push(action);
    if (mode === 'self') return json({ code: 'independent_review_required' }, 403);
    if (mode === 'mfa') return json({ code: 'recent_auth_required' }, 403);
    if (mode === 'slow-write') await writeGate.promise;
    if (mode === 'stale') {
      row.version++;
      return json({ code: 'stale_version' }, 409);
    }
    row.version++;
    row.status = {
      approve: 'approved',
      reject: 'rejected',
      publish: 'published',
      archive: 'archived',
    }[action];
    if (mode === 'lost') return route.abort();
    return json({ id: row.id, status: row.status, version: row.version });
  });
  const btn = (name) => p.getByRole('button', { name, exact: true });
  const ticket = p.getByLabel('Announcement reason ticket');
  const confirm = btn('Confirm decision');
  const choose = p.getByLabel('Choose an assigned village', { exact: true });
  async function login() {
    await p.getByLabel('Staff name').fill('test-staff');
    await p.getByLabel('Password', { exact: true }).fill(randomUUID());
    await p.getByLabel('Authenticator code (6 digits)').fill(String(randomInt(100000, 1000000)));
    await btn('Sign in').click();
    await btn('Sign in').waitFor({ state: 'hidden' });
  }
  async function select(id) {
    await choose.selectOption(id);
    await btn('View announcement queue').click();
  }
  async function act(name) {
    await btn(name).click();
    await ticket.fill('CASE-1');
    await confirm.click();
  }
  const fits = () => p.evaluate(() => document.documentElement.scrollWidth <= innerWidth);
  await p.goto(origin + '/admin/');
  await p.getByRole('heading', { name: 'Village Admin assignments' }).waitFor();
  assert.equal(await btn('View announcement queue').count(), 0);
  assert.equal(reads + counts, 0);
  role = 'VillageAdmin';
  await btn('Check access again').click();
  await select(village);
  await p
    .getByRole('region', { name: 'Announcement review: Village A' })
    .getByText('Loading…')
    .waitFor();
  readGate.resolve();
  mode = 'normal';
  await p.getByText('Submitted and approved: 2').waitFor();
  await p.getByText('<b>Resident wording</b>', { exact: true }).waitFor();
  assert.equal(await btn('Publish').count(), 0);
  assert.equal(await btn('Archive').count(), 0);
  await btn('Older announcements').click();
  await p.getByRole('heading', { name: 'Library hours' }).waitFor();
  await select(other);
  await p.getByText('Submitted and approved: 0').waitFor();
  assert.equal(await btn('Newest announcements').count(), 0);
  mode = 'read-error';
  await select(village);
  await p.getByText('Could not load announcements.').waitFor();
  mode = 'normal';
  await btn('Reload announcement queue').click();
  await btn('Approve').waitFor();
  await ctx.setOffline(true);
  await p.getByText('Offline. Reconnect to review announcements.').waitFor();
  assert.equal(await btn('Approve').count(), 0);
  await ctx.setOffline(false);
  await btn('Approve').click();
  await ticket.fill('bad ticket');
  assert(await confirm.isDisabled());
  await ticket.fill('CASE-1');
  await confirm.focus();
  await p.keyboard.press('Enter');
  await login();
  assert.equal(writes.length, 0);
  mode = 'mfa';
  await confirm.click();
  await login();
  assert.deepEqual(writes, ['approve']);
  mode = 'self';
  await confirm.click();
  await p.getByText(/You cannot review your own announcement/).waitFor();
  assert(await confirm.isDisabled());
  await btn('Cancel decision').click();
  mode = 'stale';
  await act('Approve');
  await p.getByText(/The announcement changed/).waitFor();
  mode = 'slow-write';
  await act('Approve');
  await p.getByText('Submitting announcement decision…').waitFor();
  assert(await confirm.isDisabled());
  await confirm.evaluate((el) => el.click());
  writeGate.resolve();
  await p.getByText(/Approved, not published/).waitFor();
  assert.deepEqual(writes, ['approve', 'approve', 'approve', 'approve']);
  assert.equal(await btn('Approve').count(), 0);
  mode = 'normal';
  await act('Publish');
  await p.getByText('Published in this view').waitFor();
  await act('Archive');
  await btn('Archive').waitFor({ state: 'hidden' });
  await p.getByText('Submitted and approved: 1').waitFor();
  await btn('Reject').click();
  assert(await confirm.isDisabled());
  assert.equal(await ticket.count(), 0);
  await p.getByLabel('Review note visible to the applicant').selectOption('private-information');
  await p.locator('header select').selectOption('te');
  await p.getByRole('heading', { name: 'తిరస్కరించండి: గ్రామం అ' }).waitFor();
  assert(await fits());
  mode = 'lost';
  await btn('నిర్ణయాన్ని నిర్ధారించండి').click();
  await p.getByText(/నిర్ణయం నమోదైందో లేదో తెలియదు/).waitFor();
  await p.getByText('ఈ పేజీలో ప్రకటనలు లేవు.').waitFor();
  assert.deepEqual(writes.slice(4), ['publish', 'archive', 'reject']);
  assert(await fits());
  await p.locator('header select').selectOption('en');
  mode = 'lost-scope';
  await btn('Reload announcement queue').click();
  await p.getByText('This village is no longer accessible.').waitFor();
  assert.equal(await btn('Archive').count(), 0);
  await finish();
  console.log(
    `PASS ${width}x800 announcement review: scoped count/page, offline/retry, CSRF/MFA, no self-approval, stale/slow writes, separate publish/archive, applicant-safe rejection and lost response, EN/TE layout.`,
  );
}
try {
  for (const width of [1280, 360]) await run(width);
} finally {
  await browser.close();
}
