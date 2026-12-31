// Disposable local customer only: changes the account preference and places two synthetic orders.
// Set SIGNIN_PHONE, SIGNIN_CODE, MANDAL_LABEL (full picker label), VILLAGE_NAME (English display name)
// and optionally VILLAGE_LABEL (full picker label when duplicate names need an LGD code).
import { join } from 'node:path';
import { launch } from './cdp.mjs';
const SIGNIN_PHONE = process.env.SIGNIN_PHONE;
const SIGNIN_CODE = process.env.SIGNIN_CODE;
const MANDAL_LABEL = process.env.MANDAL_LABEL;
const VILLAGE_NAME = process.env.VILLAGE_NAME;
const SWITCH_NAME = process.env.SWITCH_VILLAGE_NAME; // A second active village in the same mandal.
const firstCheckout = process.env.FIRST_CHECKOUT === '1'; // Customer with no saved preference.
const VILLAGE_LABEL = process.env.VILLAGE_LABEL;
if (![SIGNIN_PHONE, SIGNIN_CODE, MANDAL_LABEL, VILLAGE_NAME, SWITCH_NAME].every(Boolean))
  throw Error('Missing local smoke configuration');
const base = new URL(process.env.BASE_URL ?? 'http://localhost:5080');
if (!['localhost', '127.0.0.1'].includes(base.hostname))
  throw Error('Use a local synthetic backend');
// Both profiles use the same identity. Respect the OTP resend interval; never reset the limiter.
let challengeRequested = 0;
for (const fresh of [false, true]) {
  const mode = fresh ? 'mobile' : 'desktop';
  const b = await launch({
    port: fresh ? 9342 : 9341,
    mobile: fresh,
    width: fresh ? 400 : 1280,
    height: fresh ? 860 : 900,
  });
  try {
    const shot = async (step) => {
      if (process.env.SHOT_DIR)
        await b.shot(join(process.env.SHOT_DIR, `${mode}-village-${step}.png`));
    };
    const switchLabel = (name) => `Switch village. Current village: ${name}`;
    const choose = async (name) => {
      await b.waitForText('Your mandal');
      await b.waitForText(MANDAL_LABEL.split(',')[0]);
      await b.clickLabel(MANDAL_LABEL);
      await b.waitForText(name);
      await b.clickLabel(name === VILLAGE_NAME && VILLAGE_LABEL ? VILLAGE_LABEL : `Select ${name}`);
    };
    const verifyHome = async (name) => {
      await b.waitForText('Quick actions');
      if (!(await b.rect(`[aria-label=${JSON.stringify(switchLabel(name))}]`)))
        throw Error('Wrong village on Home');
    };
    const initial = fresh ? SWITCH_NAME : VILLAGE_NAME;
    const next = fresh ? VILLAGE_NAME : SWITCH_NAME;
    const reviewCart = async () => {
      await b.clickText('Order now');
      const shop = process.env.SHOP_NAME ?? 'Sri Venkateswara Kirana';
      await b.waitForText(shop);
      await b.clickLabel(shop);
      await b.waitForText('Add');
      await b.clickLabel('Add');
      await b.clickText('Review order');
    };
    if (!fresh) {
      await b.goto(`${base.origin}/village`);
      await choose(initial);
      await verifyHome(initial);
      await b.waitForText('Browsing');
    }
    if (!fresh && firstCheckout) await reviewCart();
    else await b.goto(`${base.origin}/sign-in`);
    await b.waitForText('Mobile number');
    await b.clickLabel('Mobile number');
    await b.send('Input.insertText', { text: SIGNIN_PHONE });
    await b.sleep(Math.max(0, challengeRequested + 61000 - Date.now()));
    await b.clickText('Send code');
    await b.waitForText('Nothing was sent by SMS');
    challengeRequested = Date.now();
    await b.clickLabel('Code');
    await b.send('Input.insertText', { text: SIGNIN_CODE });
    await b.clickText('Sign in');
    if (fresh || !firstCheckout) {
      await b.waitForText('Continue to village');
      await b.clickText('Continue to village');
    }
    // Desktop may resume a prior run. Only mobile must restore directly, without a picker.
    if (!fresh) {
      if (firstCheckout) {
        await b.waitForText('Delivery address');
        // Leaving checkout must still send an unselected account to the picker, not guest Home.
        await b.goto(`${base.origin}/`);
      } else await b.goto(`${base.origin}/village`);
      await choose(initial);
    }
    await verifyHome(initial);
    if (await b.hasText('Browsing')) throw Error('Unexpected guest context');
    await shot('initial');
    await b.clickLabel(switchLabel(initial));
    await choose(next);
    await verifyHome(next);
    await b.goto(`${base.origin}/`);
    await verifyHome(next);
    await shot('switched');
    console.log(`PASS ${mode}: signed-in Home, switch and reload`);
    await reviewCart();
    await b.waitForText('Delivery address');
    await b.clickLabel('Delivery address');
    await b.send('Input.insertText', { text: 'Synthetic rehearsal delivery address' });
    await b.clickLabel('Contact phone');
    await b.send('Input.insertText', { text: SIGNIN_PHONE });
    await b.clickText('Place order');
    await b.waitForText('Order placed');
    await shot('ordered');
    console.log(`PASS ${mode}: order confirmed after village change`);
    await b.goto(`${base.origin}/home`);
    await verifyHome(next);
    await b.clickLabel('Sign in');
    await b.waitForText('Signed in at');
    await b.clickText('Sign out');
    await b.waitForText('Mobile number');
    await b.clickLabel('Back');
    if (fresh) await b.waitForText('Get started');
    else {
      await verifyHome(initial);
      await b.waitForText('Browsing');
    }
    await shot('guest');
    console.log(`PASS ${mode}: signed-out guest context`);
  } finally {
    await b.close();
  }
}
