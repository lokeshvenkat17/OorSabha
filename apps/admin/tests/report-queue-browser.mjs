// Run against the static admin export; every network request is intercepted.
import assert from 'node:assert/strict';
import { randomInt, randomUUID } from 'node:crypto';
import { browser, isolated, origin } from './isolated-browser.mjs';

async function run(width) {
  const [village, other, csrf, cursor, privateMarker] = Array.from({ length: 5 }, () =>
    randomUUID(),
  );
  const row = (category, parentId) => ({
    id: randomUUID(),
    targetId: randomUUID(),
    parentId,
    category,
    body: '<b>test</b> 00000-00000',
    hidden: !!parentId,
    createdAt: new Date().toISOString(),
    // Unexpected response properties must never become display fields.
    reporter: privateMarker,
    phone: '000-000-0000',
  });
  const post = row('spam', null),
    comment = row('abuse', post.targetId),
    last = row('unsafe', null);
  const pages = (items, nextCursor = null) => ({
    items,
    page: { hasMore: !!nextCursor, nextCursor },
  });
  let rows = [post, comment, last],
    role = 'PlatformAdmin',
    assignment = true,
    reads = 0,
    mode = 'normal',
    loginCount = 0;
  const readGate = Promise.withResolvers(),
    writeGate = Promise.withResolvers();
  const writes = [];
  const { p, ctx, finish } = await isolated(width, async (route, path) => {
    const req = route.request(),
      json = (data, status = 200, headers = {}) => route.fulfill({ status, json: data, headers });
    if (path === '/admin/me') return json({ role, name: 'test-staff' });
    if (path === '/auth/csrf') return json({ csrfToken: csrf });
    if (req.method() !== 'GET') {
      assert.equal(req.headers()['x-staff-request'], '1');
      assert.equal(req.headers()['x-csrf-token'], csrf);
    }
    if (path === '/admin/workspace/login') {
      loginCount++;
      return route.fulfill({ status: 204 });
    }
    assert.equal(role, 'VillageAdmin');
    if (path === '/admin/workspace/villages')
      return json([
        ...(assignment ? [{ villageId: village, nameEn: 'Village A', nameLocal: 'గ్రామం అ' }] : []),
        { villageId: other, nameEn: 'Village B', nameLocal: 'గ్రామం ఆ' },
      ]);
    const [, id, resource] = path.match(/^\/admin\/workspace\/villages\/([^/]+)\/(.+)$/) || [];
    assert([village, other].includes(id));
    if (resource === 'description')
      return json({ villageId: id, description: '', version: 0 }, 200, { ETag: '"v0"' });
    if (resource === 'contacts') return json(pages([]));
    if (req.method() === 'GET') {
      assert.equal(resource, 'reports');
      reads++;
      const params = new URL(req.url()).searchParams;
      assert.equal(params.get('limit'), '10');
      if (id === other) {
        assert.equal(params.get('cursor'), null);
        return json(pages([]));
      }
      if (mode === 'denied-read') return json({ code: 'not_found' }, 404);
      if (mode === 'read-error') return route.abort('internetdisconnected');
      if (mode === 'loading') await readGate.promise;
      if (params.has('cursor')) {
        assert.equal(params.get('cursor'), cursor);
        return json(pages(rows.slice(1)));
      }
      return json(pages(rows.slice(0, 1), rows.length > 1 ? cursor : null));
    }
    assert.equal(id, village);
    assert.equal(req.method(), 'POST');
    const reportId = resource.match(/^reports\/([^/]+)\/resolution$/)?.[1];
    assert(reportId);
    const body = req.postDataJSON();
    assert.deepEqual(body, {
      decision: reportId === comment.id ? 'remove' : 'dismiss',
      reason: 'CASE-2',
    });
    writes.push([reportId, body]);
    if (mode === 'denied-write') {
      assignment = false;
      return json({ code: 'not_found' }, 404);
    }
    if (mode === 'mfa') return json({ code: 'recent_auth_required' }, 403);
    if (mode === 'lost') {
      rows = rows.filter((x) => x.id !== reportId);
      return route.abort();
    }
    if (mode === 'slow') await writeGate.promise;
    rows = rows.filter((x) => x.id !== reportId);
    if (mode === 'stale') return json({ code: 'already_resolved' }, 409);
    return route.fulfill({ status: 204 });
  });
  const btn = (name) => p.getByRole('button', { name, exact: true });
  const picker = p.getByLabel('Choose an assigned village', { exact: true });
  const decision = p.getByRole('combobox', { name: 'Decision', exact: true });
  const reason = p.getByLabel('Moderation reason ticket');
  const confirm = btn('Confirm decision');
  async function login() {
    await p.getByLabel('Staff name').fill('test-staff');
    await p.getByLabel('Password', { exact: true }).fill(randomUUID());
    await p.getByLabel('Authenticator code (6 digits)').fill(String(randomInt(100000, 1000000)));
    await btn('Sign in').click();
    await btn('Sign in').waitFor({ state: 'hidden' });
  }
  async function open(id) {
    await picker.selectOption(id);
    await btn('View open reports').click();
  }
  async function edit(d) {
    await btn('Review report').first().click();
    await decision.selectOption(d);
    await reason.fill('CASE-2');
  }
  await p.goto(origin + '/admin/');
  await p.getByRole('heading', { name: 'Village Admin assignments' }).waitFor();
  assert.equal(await btn('View open reports').count(), 0);
  assert.equal(reads, 0);
  role = 'VillageAdmin';
  await btn('Check access again').click();
  mode = 'loading';
  await open(village);
  await p.getByText('Loading open reports…').waitFor();
  readGate.resolve();
  await p.getByText('Post · Spam').waitFor();
  assert(await p.getByText('<b>test</b> ••••', { exact: true }).isVisible());
  assert(!/00000|000-000/.test(await p.locator('body').innerText()));
  assert(!(await p.locator('body').innerText()).includes(privateMarker));
  mode = 'normal';
  await btn('Older reports').click();
  await p.getByText('Comment · Abuse').waitFor();
  await p.getByText('Already hidden').waitFor();
  await open(other);
  await p.getByText('No open reports on this page.').waitFor();
  assert.equal(await btn('Newest reports').count(), 0);
  assert.equal(await btn('Review report').count(), 0);
  mode = 'read-error';
  await open(village);
  await p.getByText(/Could not load reports/).waitFor();
  mode = 'normal';
  await btn('Reload reports').click();
  await p.getByText('Post · Spam').waitFor();
  await ctx.setOffline(true);
  await p.getByText(/You are offline/).waitFor();
  assert.equal(await btn('Review report').count(), 0);
  await ctx.setOffline(false);
  await edit('dismiss');
  await reason.fill('bad ticket');
  assert(await confirm.isDisabled());
  await reason.fill('CASE-2');
  await confirm.click();
  await login();
  assert.equal(writes.length, 0);
  mode = 'mfa';
  await confirm.click();
  await login();
  assert.equal(loginCount, 2);
  assert.equal(writes.length, 1);
  mode = 'lost';
  await confirm.click();
  await p.getByText(/The outcome is unknown/).waitFor();
  assert(await decision.isDisabled());
  assert(await reason.evaluate((el) => el.readOnly));
  mode = 'slow';
  await btn('Retry same decision').click();
  await p.getByText('Submitting decision…').waitFor();
  assert(await btn('Retry same decision').isDisabled());
  writeGate.resolve();
  await p.getByText('Report resolved.').waitFor();
  assert.deepEqual(writes[2], writes[1]);
  await edit('remove');
  await p.getByText(/hides this comment/).waitFor();
  await p.locator('header select').selectOption('te');
  await p.getByRole('heading', { name: 'ఫిర్యాదును సమీక్షించండి: గ్రామం అ' }).waitFor();
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  mode = 'normal';
  await btn('నిర్ణయాన్ని నిర్ధారించండి').click();
  await p.getByText('ఫిర్యాదు పరిష్కరించబడింది.').waitFor();
  await p.locator('header select').selectOption('en');
  await edit('dismiss');
  mode = 'stale';
  await confirm.click();
  await p.getByText(/Someone already resolved/).waitFor();
  await p.getByText('No open reports on this page.').waitFor();
  assert.equal(writes.length, 5);
  mode = 'denied-read';
  await btn('Reload reports').click();
  await p.getByText('This village is no longer accessible.').waitFor();
  assert.equal(await btn('Review report').count(), 0);
  rows = [post];
  mode = 'normal';
  await open(village);
  await edit('dismiss');
  mode = 'denied-write';
  await confirm.click();
  await p.getByText('This village is no longer accessible.').waitFor();
  assert.equal(await btn('Confirm decision').count(), 0);
  assert.equal(await p.getByText('Post · Spam').count(), 0);
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await finish();
  console.log(
    `PASS ${width}x800: scoped queue, cursor, empty/slow/offline/failed/denied, privacy, MFA, CSRF, uncertain retry, conflict, removal and dismissal, EN/TE.`,
  );
}
try {
  for (const width of [1280, 360]) await run(width);
} finally {
  await browser.close();
}
