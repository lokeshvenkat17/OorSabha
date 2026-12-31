import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
const { chromium } = await import(process.env.PLAYWRIGHT_MODULE || 'playwright-core');
export const browser = await chromium.launch({ executablePath: process.env.CHROME_BIN });
export const origin = 'https://workspace.invalid';
export async function isolated(width, handler) {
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
