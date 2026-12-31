import { QueryClient } from '@tanstack/react-query';
import { meKey } from '../src/api/account';
import { get, request, sessionWriteHeaders } from '../src/api/http';
import { clearSessionCache } from '../src/api/useSignOut';
import { preferenceKey, savePreference } from '../src/api/villagePreference';

jest.mock('../src/api/account', () => ({ fetchMe: jest.fn(), meKey: ['session', 'me'] }));
jest.mock('../src/api/http', () => ({
  ...jest.requireActual('../src/api/http'),
  get: jest.fn(),
  request: jest.fn(),
  sessionWriteHeaders: jest.fn(),
}));
const me = jest.mocked(get);
const send = jest.mocked(request);
beforeEach(() => {
  jest.clearAllMocks();
  jest.mocked(sessionWriteHeaders).mockResolvedValue({});
  me.mockResolvedValue({
    id: 'a',
    signedInAt: '',
    sessionChannel: '',
    profile: { displayName: 'A' },
  });
});
it('never submits a choice when the session belongs to another person', async () => {
  await expect(savePreference('b', 'v')).rejects.toMatchObject({ status: 401 });
  expect(send).not.toHaveBeenCalled();
});
it('sends only the chosen ID with the bound session and requires confirmation', async () => {
  send.mockResolvedValue({ ok: true, status: 200, data: { villageId: 'different' } });
  await expect(savePreference('a', 'v')).rejects.toThrow();
  expect(send).toHaveBeenCalledWith('PUT', '/api/v1/me/village', {
    body: { villageId: 'v' },
    boundHeaders: {},
  });
  send.mockResolvedValue({ ok: false, status: 404, problem: { code: 'not_found' } });
  await expect(savePreference('a', 'v')).rejects.toMatchObject({ status: 404 });
});
it('drops preferences, private portal data and temporary browsing on logout', async () => {
  const client = new QueryClient();
  const privateKeys = [
    preferenceKey('a'),
    ['session', 'browse', 'a'],
    ['session', 'seller', 'orders'],
    ['session', 'agent', 'mine'],
  ];
  for (const key of privateKeys) client.setQueryData(key, 'private');
  client.setQueryData(['geo'], 'public');
  await clearSessionCache(client);
  expect(client.getQueryData(meKey)).toBeNull();
  expect(privateKeys.every((key) => client.getQueryData(key) === undefined)).toBe(true);
  expect(client.getQueryData(['geo'])).toBe('public');
  client.clear();
});
