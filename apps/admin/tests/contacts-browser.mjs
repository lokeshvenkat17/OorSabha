// Run after the Next and Expo web exports. All responses are synthetic, including the staff session.
import assert from 'node:assert/strict';
import { randomInt, randomUUID } from 'node:crypto';
import { contactCopy } from '../app/contact-copy.ts';
import { copy } from '../app/copy.ts';
import { workspaceCopy } from '../app/workspace-copy.ts';
import en from '../../mobile/src/i18n/locales/en.json' with { type: 'json' };
import te from '../../mobile/src/i18n/locales/te.json' with { type: 'json' };
import { browser, isolated, origin } from './isolated-browser.mjs';
const iso = (delta) => new Date(Date.now() + delta).toISOString();
const token = 'opaque+page/=?';
const page = (items, nextCursor = null) => ({ items, page: { hasMore: !!nextCursor, nextCursor } });
const fields = (name) => ({
  institution: name,
  category: 'school-office',
  publicationBasis: 'institution-published-office-landline',
  officeLandline: '+91-8577-' + '2'.padEnd(6, '0'),
  sourceUrl: 'https://sample.gov.in/office/' + 's'.repeat(120),
  nextReviewAt: iso(2 * 86400000),
  expiresAt: iso(5 * 86400000),
});
const noOverflow = async (p) =>
  assert(await p.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
async function staff(width, lang) {
  const t = contactCopy[lang],
    session = copy[lang],
    ws = workspaceCopy[lang];
  const village = randomUUID(),
    csrf = randomUUID(),
    base = `/admin/workspace/villages/${village}`;
  const authored = fields('Sample School');
  const later = {
    contactId: randomUUID(),
    contact: fields('Another Office'),
    reviewedAt: null,
    state: 'draft',
    revision: 1,
    version: 1,
  };
  let actor,
    row,
    author,
    error = 'read',
    writes = 0,
    logins = 0,
    pages = 0;
  const { p, finish } = await isolated(width, async (r, path) => {
    const req = r.request(),
      json = (body, status = 200, headers = {}) => r.fulfill({ json: body, status, headers });
    if (path === '/auth/csrf') return json({ csrfToken: csrf });
    if (req.method() !== 'GET') {
      assert.equal(req.headers()['x-csrf-token'], csrf);
      assert.equal(req.headers()['x-staff-request'], '1');
    }
    if (path === '/me') return json({}, 401);
    if (path === '/admin/me')
      return actor ? json({ name: actor, role: 'VillageAdmin' }) : json({}, 401);
    if (path === '/admin/workspace/login') {
      actor = req.postDataJSON().name;
      logins++;
      return r.fulfill({ status: 204 });
    }
    if (path === '/admin/logout') {
      actor = null;
      return r.fulfill({ status: 204 });
    }
    assert(actor);
    if (path === '/admin/workspace/villages')
      return json([{ villageId: village, nameEn: 'Sample Village', nameLocal: 'నమూనా గ్రామం' }]);
    if (path === base + '/description')
      return json({ villageId: village, description: '', version: 0 }, 200, { ETag: '"test"' });
    if (path === base + '/contacts') {
      assert.equal(req.method(), 'GET');
      const search = new URL(req.url()).searchParams;
      assert.equal(search.get('limit'), '10');
      if (error === 'read') {
        error = null;
        return json({}, 503);
      }
      if (error === 'revoked') return json({}, 404);
      if (search.has('cursor')) {
        assert.equal(search.get('cursor'), token);
        pages++;
        return json(page([later]));
      }
      return json(row ? page([row], token) : page([]));
    }
    const [id, action] = path.slice((base + '/contacts/').length).split('/');
    assert(path.startsWith(base + '/contacts/'));
    assert.match(id, /^[a-f0-9-]{36}$/);
    if (row) assert.equal(id, row.contactId);
    const { expectedVersion, reason, ...contact } = req.postDataJSON();
    assert.equal(expectedVersion, row?.version ?? 0);
    assert.equal(reason, 'TEST-OFFICE');
    writes++;
    if (error === 'stale') {
      error = null;
      row.version++;
      return json({ code: 'version_mismatch' }, 409);
    }
    if (error === 'reauth') {
      error = null;
      return json({ code: 'recent_auth_required' }, 403);
    }
    if (action === 'draft') {
      assert.equal(req.method(), 'PUT');
      assert.deepEqual(Object.keys(contact).sort(), Object.keys(authored).sort());
      assert.equal(contact.publicationBasis, authored.publicationBasis);
      assert.equal(contact.sourceUrl, authored.sourceUrl);
      assert.equal(contact.officeLandline, authored.officeLandline);
      assert(Date.parse(contact.nextReviewAt) > Date.now());
      assert(Date.parse(contact.expiresAt) > Date.now());
      author = actor;
      row = {
        contactId: id,
        contact,
        state: 'draft',
        version: expectedVersion + 1,
        revision: (row?.revision ?? 0) + 1,
        reviewedAt: null,
      };
    } else {
      assert.equal(req.method(), 'POST');
      assert.deepEqual(contact, {});
      if (action === 'review') {
        if (author === actor) return json({ code: 'independent_review_required' }, 403);
        assert.equal(row.state, 'draft');
        row.state = 'reviewed';
        row.reviewedAt = iso(0);
      } else if (action === 'publish') {
        assert.equal(row.state, 'reviewed');
        row.state = 'published';
      } else {
        assert.equal(action, 'withdraw');
        row.state = 'withdrawn';
      }
      row.version++;
    }
    if (error === 'lost') {
      error = null;
      return r.abort();
    }
    return json(row);
  });
  const btn = (name) => p.getByRole('button', { name, exact: true });
  const has = (text) => p.getByText(text, { exact: true }).waitFor();
  async function login(name, challenge = false) {
    if (!challenge) {
      await btn(session.login).click();
      await p.getByLabel(session.mode).selectOption('village');
    }
    await p.getByLabel(session.name, { exact: true }).fill(name);
    await p.getByLabel(session.password, { exact: true }).fill(randomUUID());
    await p.getByLabel(session.code, { exact: true }).fill(String(randomInt(100000, 1000000)));
    await btn(session.submit).click();
    await p.getByLabel(session.name, { exact: true }).waitFor({ state: 'hidden' });
    if (!challenge) await p.getByLabel(ws.choose, { exact: true }).selectOption(village);
  }
  async function confirm(action) {
    await btn(t[action]).click();
    await p.getByLabel(t.reason, { exact: true }).fill('TEST-OFFICE');
    await btn(t[action]).click();
  }
  await p.goto(origin + '/admin/');
  await p.locator('header select').selectOption(lang);
  await login('sample-author');
  await has(t.unavailable);
  await btn(t.reload).click();
  await has(t.empty);
  await btn(t.new).click();
  await p.getByLabel(t.category, { exact: true }).selectOption('school-office');
  await p.getByLabel(t.institution, { exact: true }).fill(authored.institution);
  await p.getByLabel(t.landline, { exact: true }).fill(authored.officeLandline);
  await p.getByLabel(t.source, { exact: true }).fill('https://sample.gov.in.invalid/private');
  await p
    .getByLabel(t.nextReview + ' (IST)', { exact: true })
    .fill(authored.nextReviewAt.slice(0, 16));
  await p.getByLabel(t.expiry + ' (IST)', { exact: true }).fill(authored.expiresAt.slice(0, 16));
  await p.getByLabel(t.reason, { exact: true }).fill('TEST-OFFICE');
  await btn(t.create).click();
  await has(t.invalid);
  assert.equal(writes, 0);
  await p.getByLabel(t.source, { exact: true }).fill(authored.sourceUrl);
  error = 'lost';
  await btn(t.create).click();
  await has(t.unknown);
  assert(await btn(t.create).isDisabled());
  await btn(t.reload).click();
  await has(authored.institution);
  await noOverflow(p);
  await btn(t.next).click();
  await has(later.contact.institution);
  assert.equal(pages, 1);
  await btn(t.previous).click();
  await has(authored.institution);
  await confirm('review');
  await has(t.independent);
  assert(await btn(t.review).isDisabled());
  await btn(t.reload).click();
  await btn(session.logout).click();
  await login('sample-reviewer');
  assert.equal(await btn(t.publish).count(), 0);
  error = 'reauth';
  await confirm('review');
  await login('sample-reviewer', true);
  assert.equal(logins, 3);
  assert.equal(await p.getByLabel(t.reason, { exact: true }).inputValue(), 'TEST-OFFICE');
  // Step-up does not automatically resubmit the buffered command.
  assert.equal(row.state, 'draft');
  await btn(t.review).click();
  await has(t.saved);
  await btn(t.publish).waitFor();
  await confirm('publish');
  await has(t.saved);
  assert.equal(row.state, 'published');
  async function correction() {
    await btn(t.correct).click();
    await has(t.correctionHelp);
    await p.getByLabel(t.institution, { exact: true }).fill('Corrected School');
    await p.getByLabel(t.reason, { exact: true }).fill('TEST-OFFICE');
    await btn(t.saveCorrection).click();
  }
  error = 'stale';
  await correction();
  await has(t.stale);
  assert(await btn(t.saveCorrection).isDisabled());
  await btn(t.reload).click();
  await correction();
  await has(t.saved);
  await has('Corrected School');
  assert.equal(row.revision, 2);
  assert.equal(row.state, 'draft');
  await btn(t.withdraw).click();
  await has(t.withdrawHelp);
  await p.getByLabel(t.reason, { exact: true }).fill('TEST-OFFICE');
  await btn(t.withdraw).click();
  await has(t.saved);
  assert.equal(row.state, 'withdrawn');
  error = 'revoked';
  await btn(t.reload).click();
  await has(ws.denied);
  assert.equal(await p.getByRole('article').count(), 0);
  await finish();
  console.log(
    `PASS contacts workspace ${width}px ${lang}: draft, two actors, separate review/publish, correction, withdrawal, cursors, stale, CSRF, step-up, lost response and revocation.`,
  );
}
async function resident(width, lang) {
  const t = (lang === 'en' ? en : te).contacts,
    id = randomUUID(),
    n = { officialName: 'Sample Village', displayName: 'Sample Village', nameLanguage: 'en' };
  const row = {
    contactId: randomUUID(),
    contact: fields('Sample School'),
    reviewedAt: iso(-86400000),
  };
  const next = { ...row, contactId: randomUUID(), contact: fields('Another School') };
  let error = 429,
    pages = 0;
  const { p, ctx, finish } = await isolated(width, async (r, path) => {
    if (path === '/me' || path === '/auth/web/refresh') return r.fulfill({ json: {}, status: 401 });
    if (path === '/auth/csrf') return r.fulfill({ json: { csrfToken: randomUUID() } });
    if (path === `/villages/${id}`)
      return r.fulfill({ json: { id, ...n, district: n, state: n, subdistrict: n } });
    if (path === `/villages/${id}/description`)
      return r.fulfill({ json: { villageId: id, description: '', version: 0 } });
    assert.equal(path, `/villages/${id}/contacts`);
    assert.equal(r.request().method(), 'GET');
    assert.equal(r.request().headers()['accept-language'], lang);
    const q = new URL(r.request().url()).searchParams;
    assert.equal(q.get('limit'), '10');
    if (error) return r.fulfill({ json: {}, status: error });
    if (q.has('cursor')) {
      assert.equal(q.get('cursor'), token);
      pages++;
      return r.fulfill({ json: page([next]) });
    }
    return r.fulfill({ json: page([row], token) });
  });
  await ctx.addInitScript(
    ({ id, lang }) =>
      localStorage.setItem(
        'villora.demo.v1',
        JSON.stringify({ version: 2, language: lang, onboarded: true, villageId: id }),
      ),
    { id, lang },
  );
  await p.clock.install();
  await p.goto(origin + '/directory');
  const btn = (name) => p.getByRole('button', { name, exact: true });
  const has = (text) => p.getByText(text, { exact: true }).waitFor();
  await has(t.limited);
  error = 0;
  await btn(t.refresh).click();
  await has(row.contact.institution);
  await p.getByRole('link', { name: t.source.replace('{{url}}', row.contact.sourceUrl) }).waitFor();
  await has(t.line.replace('{{number}}', row.contact.officeLandline));
  await noOverflow(p);
  await btn(t.next).click();
  await has(next.contact.institution);
  assert.equal(await p.getByText(row.contact.institution).count(), 0);
  assert.equal(pages, 1);
  await btn(t.previous).click();
  await has(row.contact.institution);
  await p.clock.fastForward(301000);
  await has(t.stale);
  assert.equal(await p.getByText(row.contact.institution).count(), 0);
  error = 404;
  await btn(t.refresh).click();
  await has(t.unavailable);
  assert.equal(await p.getByText(row.contact.institution).count(), 0);
  await finish();
  console.log(
    `PASS public contacts ${width}px ${lang}: signed-out directory, attribution, cursor navigation, outdated page, quota and inaccessible village.`,
  );
}
try {
  for (const width of [1280, 360])
    for (const lang of ['en', 'te']) {
      await staff(width, lang);
      await resident(width, lang);
    }
} finally {
  await browser.close();
}
