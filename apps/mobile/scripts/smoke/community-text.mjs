// Local disposable database only. Creates, edits, reports and deletes synthetic content.
// Two enrolled synthetic accounts, one active village, a fresh TMPDIR for Chrome profiles.
// Never print credentials, request bodies, private report IDs or browser/network logs.
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { launch } from './cdp.mjs';
const origin = process.env.COMMUNITY_SMOKE_ORIGIN;
const village = process.env.COMMUNITY_SMOKE_VILLAGE;
if (
  !/^https?:\/\/localhost:\d+$/.test(origin ?? '') ||
  !/^[\da-f-]{36}$/i.test(village ?? '') ||
  process.env.COMMUNITY_SMOKE_DISPOSABLE !== '1'
)
  throw Error('A disposable loopback rehearsal is required');
const persona = (n) => {
  const phone = n === 0 ? process.env.COMMUNITY_SMOKE_PHONE_0 : process.env.COMMUNITY_SMOKE_PHONE_1;
  const code = n === 0 ? process.env.COMMUNITY_SMOKE_CODE_0 : process.env.COMMUNITY_SMOKE_CODE_1;
  if (!phone || !code) throw Error('Missing disposable local identities');
  return { phone, code };
};
const en = JSON.parse(
  readFileSync(new URL('../../src/i18n/locales/en.json', import.meta.url), 'utf8'),
);
const te = JSON.parse(
  readFileSync(new URL('../../src/i18n/locales/te.json', import.meta.url), 'utf8'),
);
const browsers = [];
const post = `Meeting agenda ${randomUUID().slice(0, 8)}`;
const edited = `Updated ${post}`;
async function type(browser, label, text) {
  await browser.clickLabel(label);
  await browser.send('Input.insertText', { text });
}
async function open(n, mobile) {
  const user = persona(n);
  const b = await launch({
    mobile,
    width: mobile ? 390 : 1280,
    height: mobile ? 844 : 900,
    port: mobile ? 9672 : 9671,
  });
  browsers.push(b);
  await b.goto(`${origin}/sign-in`);
  await b.waitForText(en.signIn.phoneLabel);
  await type(b, en.signIn.phoneLabel, user.phone);
  await b.clickLabel(en.signIn.sendCode);
  await b.waitForText(en.signIn.codeLabel);
  await type(b, en.signIn.codeLabel, user.code);
  await b.clickLabel(en.signIn.verify);
  await b.waitForText(en.village.continue);
  // Arrange the real resident relationship through the same API as the picker. The handoff itself
  // is covered in village-restoration.mjs; the interactions below all go through the rendered UI.
  if (
    !(await b.evaluate(
      `(async()=>{const r=await fetch('/api/v1/auth/csrf'); if(!r.ok)return false; const csrf=(await r.json()).csrfToken;return (await fetch('/api/v1/me/village',{method:'PUT',headers:{'Content-Type':'application/json','X-CSRF-Token':csrf},body:JSON.stringify({villageId:${JSON.stringify(village)}})})).ok;})()`,
    ))
  )
    throw Error('Village selection not confirmed');
  return b;
}
try {
  const a = await open(0, false);
  await a.goto(`${origin}/create`);
  await a.waitForText(en.participation.postBody);
  await type(a, en.participation.postBody, post);
  await a.send('Network.enable');
  const network = { latency: 0, downloadThroughput: -1, uploadThroughput: -1 };
  await a.send('Network.emulateNetworkConditions', { ...network, offline: true });
  await a.clickLabel(en.participation.publish);
  await a.waitForText(en.participation.connection);
  await a.send('Network.emulateNetworkConditions', { ...network, offline: false });
  await a.clickLabel(en.participation.publish);
  await a.waitForText(en.participation.published);
  await a.clickLabel(en.participation.view);
  await a.waitForText(post);
  await a.clickLabel(en.participation.edit);
  await a.clickLabel(en.participation.editBody);
  await a.evaluate('document.activeElement.select()');
  await a.send('Input.insertText', { text: edited });
  await a.clickLabel(en.participation.save);
  await a.waitForText(edited);
  await a.waitForText(en.participation.acknowledge.replace('{{n}}', '0'));
  await a.clickLabel(en.participation.acknowledge.replace('{{n}}', '0'));
  await a.waitForText(en.participation.unacknowledge.replace('{{n}}', '1'));
  await a.clickLabel(en.participation.unacknowledge.replace('{{n}}', '1'));
  await a.waitForText(en.participation.acknowledge.replace('{{n}}', '0'));
  console.log(
    'PASS desktop web (English): offline retry, direct post, edit and acknowledgement set/clear',
  );
  const b = await open(1, true);
  await b.goto(`${origin}/more`);
  await b.waitForText(te.languages.te);
  await b.clickLabel(te.languages.te);
  await b.goto(`${origin}/community`);
  await b.waitForText(edited);
  await b.waitForText(te.participation.member);
  if (await b.hasText(te.participation.edit)) throw Error('Another author was offered editing');
  await b.clickLabel(te.participation.report);
  await b.clickLabel(te.participation.other);
  await b.clickLabel(te.participation.sendReport);
  await b.waitForText(te.participation.reported);
  await b.clickLabel(te.common.close);
  await b.clickLabel(te.post.comments.replace('{{n}}', '0'));
  await b.waitForText(te.participation.noComments);
  await type(b, te.participation.commentBody, 'సమావేశానికి వస్తాను');
  await b.clickLabel(te.participation.addComment);
  await b.waitForText(te.participation.published);
  await b.clickLabel(te.participation.editReply);
  await b.clickLabel(te.participation.editReplyBody);
  await b.evaluate('document.activeElement.select()');
  await b.send('Input.insertText', { text: 'సమావేశ సమయం చెప్పండి' });
  await b.clickLabel(te.participation.save);
  await b.waitForText('సమావేశ సమయం చెప్పండి');
  await b.clickLabel(te.participation.deleteReply);
  await b.clickLabel(te.participation.confirmDelete);
  await b.waitForText(te.participation.noComments);
  console.log(
    'PASS mobile web (Telugu): other author, private report, add/edit/delete own comment',
  );
  await a.clickLabel(en.participation.delete);
  await a.clickLabel(en.participation.confirmDelete);
  await a.waitForText(en.participation.noPosts);
  await b.clickLabel(te.participation.reload);
  await b.waitForText(te.participation.noPosts);
  console.log('PASS two sessions: confirmed post deletion disappears for both accounts');
} finally {
  for (const b of browsers) await b.close();
}
