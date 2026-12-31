// Run against the admin static export; the HTTPS route fixture never reaches the network.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { browser, isolated, origin } from './isolated-browser.mjs';
import { auditCopy } from '../app/audit-copy.ts';
import { workspaceCopy } from '../app/workspace-copy.ts';

async function run(role, lang, width) {
  const villageId = randomUUID(),
    base = `/admin/workspace/villages/${villageId}`;
  const path = role === 'PlatformAdmin' ? '/admin/audit' : `${base}/audit`;
  const kind = role === 'PlatformAdmin' ? 'village-admin.grant' : 'directory.review';
  const t = auditCopy[lang];
  let reads = 0,
    release,
    active = true,
    deny = false;
  const hold = new Promise((resolve) => {
    release = resolve;
  });
  const { p, finish } = await isolated(width, async (r, url) => {
    assert.equal(r.request().method(), 'GET');
    if (url === '/admin/me')
      return active
        ? r.fulfill({ json: { name: 'test-staff', role } })
        : r.fulfill({ status: 401, json: {} });
    if (url === '/me') return r.fulfill({ status: 401, json: {} });
    if (url === '/admin/workspace/villages')
      return r.fulfill({ json: [{ villageId, nameEn: 'Test village' }] });
    if (url === `${base}/description`)
      return r.fulfill({
        json: { villageId, description: '', version: 0 },
        headers: { ETag: '"1"' },
      });
    if (url === `${base}/contacts`)
      return r.fulfill({ json: { items: [], page: { hasMore: false, nextCursor: null } } });
    assert.equal(url, path);
    reads++;
    if (reads === 1) {
      await hold;
      return r.fulfill({ status: 503, json: {} });
    }
    if (deny) {
      active = false;
      return r.fulfill({ status: 401, json: {} });
    }
    const older = new URL(r.request().url()).searchParams.get('cursor');
    if (older) assert.equal(older, 'opaque+page/=?');
    const items = older
      ? []
      : [{ kind, occurredAt: '2026-12-01T07:30:00Z', reason: 'private-marker' }];
    return r.fulfill({
      json: { items, page: { hasMore: !older, nextCursor: older ? null : 'opaque+page/=?' } },
    });
  });
  await p.goto(origin + '/admin/');
  await p.locator('header select').selectOption(lang);
  if (role === 'VillageAdmin')
    await p.getByLabel(workspaceCopy[lang].choose, { exact: true }).selectOption(villageId);
  const btn = (name) => p.getByRole('button', { name, exact: true });
  await btn(t.open).waitFor();
  assert.equal(reads, 0);
  await btn(t.open).click();
  await p.getByText(t.busy).waitFor();
  release();
  await p.getByText(t.error).waitFor();
  await btn(t.retry).click();
  const event = p.getByText(t.kinds[kind], { exact: false });
  await event.waitFor();
  assert.equal(await p.getByText('private-marker').count(), 0);
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
  await btn(t.next).click();
  await p.getByText(t.empty).waitFor();
  assert.equal(await event.count(), 0);
  await btn(t.first).click();
  await event.waitFor();
  deny = true;
  await btn(t.next).click();
  await btn(t.close).waitFor({ state: 'detached' });
  assert.equal(await event.count(), 0);
  await finish();
  console.log(`PASS ${role} ${lang} ${width}px`);
}
try {
  for (const role of ['VillageAdmin', 'PlatformAdmin']) {
    await run(role, 'te', 360);
    await run(role, 'en', 1280);
  }
} finally {
  await browser.close();
}
