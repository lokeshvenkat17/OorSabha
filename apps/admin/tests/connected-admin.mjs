// Destructive only to a fresh disposable fixture. See docs/operations/connected-admin.md.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHmac } from 'node:crypto';
import {
  lstatSync,
  mkdtempSync,
  readFileSync,
  unlinkSync,
  writeFileSync,
  rmdirSync,
} from 'node:fs';
import { join } from 'node:path';
import { setTimeout as sleep } from 'node:timers/promises';

const e = process.env,
  origin = e.Staff__Origin,
  village = e.TEST_VILLAGE_ID;
assert.equal(e.CONNECTED_DISPOSABLE, 'yes');
assert.match(origin, /^https:\/\/(localhost|127\.0\.0\.1):\d+$/);
assert.match(village, /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/);
assert(e.PGHOST?.startsWith('/') && !/[;\n]/.test(e.PGHOST));
assert.match(e.PGPORT, /^\d+$/);
for (const s of [e.PGUSER, e.PGDATABASE]) assert.match(s, /^\w+$/);
assert(
  e.ConnectionStrings__Villora ===
    `Host=${e.PGHOST};Port=${e.PGPORT};Username=${e.PGUSER};Database=${e.PGDATABASE}`,
);
assert(lstatSync(e.STAFF_PRIVATE).isDirectory() && !(lstatSync(e.STAFF_PRIVATE).mode & 0o077));
assert(!e.DEBUG && !e.PWDEBUG && !e.NODE_DEBUG);
const sql = (q) =>
  execFileSync('psql', ['-XAtw', '-v', 'ON_ERROR_STOP=1', '-c', q], {
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'ignore'],
  }).trim();
const count = (table) => Number(sql(`select count(*) from ${table}`));
for (const t of [
  'administration.platform_staff',
  'administration.village_staff',
  'administration.village_admins',
  'administration.village_admin_changes',
  'community.village_descriptions',
])
  assert.equal(count(t), 0);
const dir = mkdtempSync(join(e.STAFF_PRIVATE, 'connected-'));
let stage = 'start',
  browser;
function mark(s) {
  stage = s;
  console.log(s);
}
function code(seed, step) {
  const bits = [...seed.replace(/=+$/, '')]
    .map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0'))
    .join('');
  const key = Buffer.from(bits.match(/.{8}/g).map((b) => parseInt(b, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));
  const mac = createHmac('sha1', key).update(counter).digest();
  key.fill(0);
  return ((mac.readUInt32BE(mac[19] & 15) & 0x7fffffff) % 1000000).toString().padStart(6, '0');
}
async function login(page, name, user) {
  mark(`${name}: operator bootstrap and confirm`);
  const bundle = join(dir, name),
    confirmation = bundle + '.confirm';
  function cli(action, file) {
    execFileSync(
      'dotnet',
      [
        e.STAFF_API,
        'staff',
        ...(user ? ['village', user] : []),
        action,
        name,
        'connected-operator',
        'TEST-STAFF',
        file,
      ],
      { cwd: e.API_DIR, stdio: 'ignore' },
    );
  }
  cli('bootstrap', bundle);
  const [password, seed] = readFileSync(bundle, 'utf8').trim().split('\n');
  unlinkSync(bundle);
  const step = Math.floor(Date.now() / 30000);
  writeFileSync(confirmation, code(seed, step), { mode: 0o600, flag: 'wx' });
  cli('confirm', confirmation);
  unlinkSync(confirmation);
  await page.goto(origin + '/admin/');
  await button(page, 'Staff sign-in').click();
  if (user) await page.getByLabel('Staff sign-in type').selectOption('village');
  await page.getByLabel('Staff name').fill(name);
  await page.getByLabel('Password', { exact: true }).fill(password);
  await sleep(Math.max(0, (step + 1) * 30000 - Date.now() + 200));
  await page
    .getByLabel('Authenticator code (6 digits)')
    .fill(code(seed, Math.floor(Date.now() / 30000)));
  await write(page, 'POST', user ? '/workspace/login' : '/admin/login', 'Sign in', 204);
}
const button = (p, name) => p.getByRole('button', { name, exact: true });
async function write(p, method, suffix, label, status) {
  const [r] = await Promise.all([
    p.waitForResponse((r) => r.request().method() === method && r.url().endsWith(suffix)),
    button(p, label).click(),
  ]);
  assert.equal(r.status(), status);
}
try {
  const { chromium } = await import(e.PLAYWRIGHT_MODULE || 'playwright-core');
  // Do not pass provider/operator secrets to the browser process.
  browser = await chromium.launch({
    executablePath: e.CHROME_BIN,
    env: { HOME: e.HOME, PATH: e.PATH, TMPDIR: e.TMPDIR },
    args: e.TEST_TLS_PIN ? [`--ignore-certificate-errors-spki-list=${e.TEST_TLS_PIN}`] : [],
  });
  const page = async () => {
    const pg = await (await browser.newContext()).newPage();
    pg.setDefaultTimeout(15000);
    return pg;
  };
  const p = await page(),
    va = await page(),
    resident = await page();
  for (const pg of [p, va, resident])
    pg.on('response', (r) => {
      const path = new URL(r.url()).pathname;
      if (path.startsWith('/api/v1/'))
        console.log(r.request().method(), path.replace(/[0-9a-f-]{36}/gi, ':id'), r.status());
    });
  await login(p, 'connected-platform');
  mark('Platform village and eligible resident search');
  async function search(query) {
    await p.getByRole('searchbox').fill(query);
    await button(p, 'Search').click();
  }
  await search(e.TEST_VILLAGE);
  await p.getByRole('button', { name: `Choose village: ${e.TEST_VILLAGE}`, exact: false }).click();
  await search(e.TEST_RESIDENT);
  const incoming = p.getByRole('combobox', { name: 'Incoming resident', exact: true });
  const option = incoming.getByRole('option', { name: `${e.TEST_RESIDENT} (`, exact: false });
  await option.waitFor({ state: 'attached' });
  const user = await option.getAttribute('value');
  assert.match(user, /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/);
  await incoming.selectOption(user);
  const roster = `administration.village_admins where "VillageId"='${village}' and "UserId"='${user}'`;
  async function change(reason) {
    await p.getByLabel('Reason ticket').fill(reason);
    await write(p, 'POST', `/${village}/admins/changes`, 'Submit change', 200);
  }
  await change('TEST-GRANT');
  assert.equal(count(roster), 1);
  await p.locator('ol').getByText('Grant · TEST-GRANT', { exact: true }).waitFor();
  await login(va, 'connected-village', user);
  mark('Village description edit');
  await va.getByLabel('Choose an assigned village', { exact: true }).selectOption(village);
  const text = 'Connected public description.',
    field = va.getByLabel('Public village description', { exact: true });
  async function draft(body, ticket) {
    await field.fill(body);
    await va.getByLabel('Reason ticket').fill(ticket);
  }
  const endpoint = `/${village}/description`;
  await draft(text, 'TEST-EDIT');
  await write(va, 'PUT', endpoint, 'Save description', 200);
  mark('Public resident read');
  await resident.goto(origin);
  await resident.getByText('Get started', { exact: true }).click();
  await resident.getByLabel(e.TEST_MANDAL_LABEL, { exact: true }).click();
  await resident.getByLabel('Select ' + e.TEST_VILLAGE, { exact: true }).click();
  await resident.getByText('Quick actions', { exact: true }).waitFor();
  const read = resident.waitForResponse(
    (r) => r.url() === origin + '/api/v1/villages' + endpoint && r.status() === 200,
  );
  await resident.goto(origin + '/directory');
  await read;
  await resident.getByText(text, { exact: true }).waitFor();
  mark('Revoke with unsaved editor open');
  await draft('Must not persist.', 'TEST-REFUSED');
  await p.getByRole('combobox', { name: 'Action', exact: true }).selectOption('revoke');
  await p.getByRole('combobox', { name: 'Outgoing Village Admin', exact: true }).selectOption(user);
  await change('TEST-REVOKE');
  await write(va, 'PUT', endpoint, 'Save description', 404);
  mark('Independent PostgreSQL checks');
  assert.equal(count(roster), 0);
  assert.equal(
    sql(
      `select "Version", "Description" from community.village_descriptions where "VillageId"='${village}'`,
    ),
    '1|' + text,
  );
  assert.equal(
    sql(
      `select "Version", "Added", "Removed" from administration.village_admin_changes where "VillageId"='${village}' order by "Version"`,
    ),
    `1|${user}|\n2||${user}`,
  );
  assert.equal(
    sql(
      `select action from audit.security_events where reason in ('TEST-GRANT','TEST-EDIT','TEST-REVOKE','TEST-REFUSED') and actor_id is not null and target_id is not null and occurred_at is not null and length(correlation_id)>0 order by occurred_at`,
    ),
    'village-admin.grant\nvillage-description.update\nvillage-admin.revoke',
  );
  assert.equal(
    count(
      "audit.security_events where reason='TEST-STAFF' and action in ('staff.bootstrap','staff.confirm')",
    ),
    4,
  );
  assert.equal(
    count(
      "audit.security_events where action='staff.login' and actor_id in ('connected-platform','connected-village')",
    ),
    2,
  );
  assert.equal(
    count(
      `administration.village_admin_changes c join audit.security_events a on a.correlation_id=c."CorrelationId" and a.reason=c."Reason" and a.actor_id=c."Actor" where c."VillageId"='${village}' and a.target_type='village-admin-change' and a.actor_kind='staff' and a.actor_id='connected-platform' and a.target_id=concat(replace('${village}','-',''),'/',c."Version",'/',replace(c."Removed"::text,'-',''),'/',replace(c."Added"::text,'-',''))`,
    ),
    2,
  );
  assert.equal(
    count(
      `audit.security_events where reason='TEST-EDIT' and actor_kind='village-staff' and actor_id=replace('${user}','-','') and target_type='village-description' and target_id=replace('${village}','-','')||'/1'`,
    ),
    1,
  );
  assert.equal(
    count(
      "audit.security_events where reason='TEST-REFUSED' and action='village-description.update'",
    ),
    0,
  );
  console.log('PASS grant=1→0 receipts=1,2 description=1 revoked PUT=404');
} catch (err) {
  const line = String(err.stack).match(/connected-admin\.mjs:(\d+):/);
  console.error(
    `FAIL at ${stage} line ${line?.[1] || '?'}; detailed errors suppressed to protect credentials`,
  );
  process.exitCode = 1;
} finally {
  await browser?.close();
  for (const name of ['connected-platform', 'connected-village'])
    for (const suffix of ['', '.confirm']) {
      try {
        unlinkSync(join(dir, name + suffix));
      } catch (error) {
        if (error.code !== 'ENOENT') throw error;
      }
    }
  rmdirSync(dir);
}
