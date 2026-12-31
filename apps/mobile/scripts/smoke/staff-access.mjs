// Manual rehearsal only. Use a fresh local HTTPS API, disposable DB and confirmed synthetic-staff
// enrollment (services/api/STAFF-ACCESS.md). Do not point at a shared environment. SMOKE_PRIVATE
// contains the owner-only synthetic `bundle` and `resident` (local test phone and code, two lines).
// Run with SMOKE_ORIGIN=https://localhost:<port>. No recordings, screenshots or credential output.
import assert from 'node:assert/strict';
import { Buffer } from 'node:buffer';
import { createHmac, randomBytes } from 'node:crypto';
import { lstatSync, readFileSync, mkdtempSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { launch } from './cdp.mjs';
const origin = process.env.SMOKE_ORIGIN;
if (!/^https:\/\/localhost:\d+$/.test(origin ?? '')) throw new Error('Local HTTPS origin required');
const dir = process.env.SMOKE_PRIVATE;
if (!dir || !lstatSync(dir).isDirectory() || lstatSync(dir).mode & 0o077)
  throw new Error('Private fixture directory required');
function fixture(name) {
  const path = join(dir, name),
    st = lstatSync(path);
  if (!st.isFile() || st.mode & 0o077) throw new Error('Private synthetic fixture required');
  return readFileSync(path, 'utf8').trim().split('\n');
}
const [password, base32] = fixture('bundle');
const [phone, otp] = fixture('resident');
function currentCode() {
  const bits = [...base32.replace(/=+$/, '')]
    .map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0'))
    .join('');
  const key = Buffer.from(bits.match(/.{8}/g).map((x) => parseInt(x, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000)));
  const hash = createHmac('sha1', key).update(counter).digest();
  return String((hash.readUInt32BE(hash[19] & 15) & 0x7fffffff) % 1000000).padStart(6, '0');
}
// The driver creates Chrome profiles under tmpdir(). Keep these inside a unique private directory.
const profiles = mkdtempSync(join(dir, 'browser-'));
process.env.TMPDIR = profiles;
try {
  for (const mobile of [false, true]) {
    const b = await launch({
      width: mobile ? 360 : 1366,
      height: mobile ? 800 : 900,
      mobile,
      port: mobile ? 19472 : 19471,
    });
    try {
      await b.send('Security.setIgnoreCertificateErrors', { ignore: true }); // Disposable localhost certificate only
      const open = () => b.goto(origin + '/admin/');
      const click = (selector) => b.clickSelector(selector);
      const fill = async (name, text) => {
        await click(`input[name="${name}"]`);
        await b.send('Input.insertText', { text });
      };
      await open();
      await b.waitForText('You are signed out.');
      await b.send('Network.enable');
      await b.send('Network.setBlockedURLs', { urls: ['*/api/v1/admin/me'] });
      await click('.secondary');
      await b.waitForText('Could not confirm access.');
      assert.equal(
        await b.evaluate('!!document.querySelector("form,section>button:not(.secondary)")'),
        false,
      );
      await b.send('Network.setBlockedURLs', { urls: [] });
      await click('.secondary');
      await b.waitForText('You are signed out.');
      if (!mobile) {
        // Exercise normal resident-cookie issuance on this same origin. Return only a boolean to the driver.
        const ok =
          await b.evaluate(`(async()=>{const post=(path,body,headers={})=>fetch('/api/v1/auth/'+path,{method:'POST',headers:{'Content-Type':'application/json',...headers},body:JSON.stringify(body)});
        const c=await (await post('otp/challenges',{phone:${JSON.stringify(phone)}})).json();
        const p=await (await post('otp/challenges/'+c.challengeId+'/verify',{otp:${JSON.stringify(otp)}})).json();
        const token=await (await fetch('/api/v1/auth/csrf')).json();
        return (await post('web/exchange',{externalToken:p.externalToken},{'X-CSRF-Token':token.csrfToken})).ok;})()`);
        assert.ok(ok, 'Synthetic resident sign-in');
        await click('.secondary');
        await b.waitForText('Only the resident session is active.');
      }
      if (mobile) {
        await click('select');
        await b.send('Input.dispatchKeyEvent', {
          type: 'keyDown',
          key: 'End',
          windowsVirtualKeyCode: 35,
        });
        await b.send('Input.dispatchKeyEvent', {
          type: 'keyDown',
          key: 'Enter',
          windowsVirtualKeyCode: 13,
        });
        await b.waitForText('సిబ్బంది సైన్ ఇన్');
      }
      await click('section>button:not(.secondary)');
      assert.ok(
        await b.evaluate(
          `document.activeElement.name==='name' && document.documentElement.lang===${JSON.stringify(mobile ? 'te' : 'en')} && document.documentElement.scrollWidth<=innerWidth && [...document.querySelectorAll('input')].every(i=>i.labels.length===1 && i.getBoundingClientRect().height>=44)`,
        ),
      );
      await fill('name', 'synthetic-staff');
      await fill('password', randomBytes(24).toString('hex'));
      await fill('code', currentCode());
      await click('[type=submit]');
      await b.waitForText(mobile ? 'అభ్యర్థన తిరస్కరించబడింది' : 'Request refused.');
      assert.ok(await b.evaluate(`[...document.querySelectorAll('input')].every(i=>!i.value)`));
      await fill('name', 'synthetic-staff');
      await fill('password', password);
      // Confirmation or the previous browser consumed a step. Wait for a fresh one.
      await b.sleep(31000 - (Date.now() % 30000));
      await fill('code', currentCode());
      await click('[type=submit]');
      await b.waitForText(mobile ? 'ప్లాట్‌ఫారమ్ అడ్మిన్' : 'Platform Admin');
      await b.waitForText('synthetic-staff');
      assert.ok(
        await b.evaluate(
          `!document.querySelector('input') && !document.cookie.includes('__Host-oorsabha_staff') && !localStorage.length && !sessionStorage.length`,
        ),
      );
      await open();
      await b.waitForText('Platform Admin');
      await click('section>button:not(.secondary)');
      const after = mobile ? 'You are signed out.' : 'Only the resident session is active.';
      await b.waitForText(after);
      await open();
      await b.waitForText(after);
      console.log(
        `PASS ${mobile ? 'mobile Telugu' : 'desktop English'}: error/retry, refusal, login, reload, logout and session separation`,
      );
    } finally {
      await b.close();
    }
  }
} finally {
  rmSync(profiles, { recursive: true, force: true, maxRetries: 4, retryDelay: 250 });
}
