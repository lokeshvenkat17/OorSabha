import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook, waitFor } from '@testing-library/react-native';
import type { ReactNode } from 'react';
import { fetchMe, meKey } from '../src/api/account';
import { readPreference, savePreference } from '../src/api/villagePreference';
import { useVillageContext, VillageProvider } from '../src/state/VillageContext';

jest.mock('../src/state/DemoStateProvider', () => ({
  useDemo: () => ({ state: { villageId: 'guest' }, ready: true, actions: {} }),
}));
jest.mock('../src/api/account', () => ({ fetchMe: jest.fn(), meKey: ['session', 'me'] }));
jest.mock('../src/api/villagePreference', () => ({
  ...jest.requireActual('../src/api/villagePreference'),
  readPreference: jest.fn(),
  savePreference: jest.fn(),
}));
const account = (id: string) => ({
  id,
  signedInAt: 'today',
  profile: { displayName: id },
  sessionChannel: 'native',
});
it('ignores old guest storage, preserves the last confirmation on failure, and isolates switching accounts', async () => {
  const client = new QueryClient();
  jest.mocked(fetchMe).mockResolvedValue(account('a'));
  jest
    .mocked(readPreference)
    .mockResolvedValueOnce({ villageId: 'saved' })
    .mockResolvedValue({ villageId: null });
  const { result, unmount } = await renderHook(useVillageContext, {
    wrapper: ({ children }: { children: ReactNode }) => (
      <QueryClientProvider client={client}>
        <VillageProvider>{children}</VillageProvider>
      </QueryClientProvider>
    ),
  });
  await waitFor(() => expect(result.current.villageId).toBe('saved'));
  expect(savePreference).not.toHaveBeenCalled();
  jest.mocked(savePreference).mockRejectedValueOnce(new Error('not_found'));
  await expect(result.current.select('inactive')).rejects.toThrow();
  expect(result.current.villageId).toBe('saved');
  await act(async () => {
    result.current.browse('inactive');
  });
  await waitFor(() => expect(result.current.villageId).toBe('inactive'));
  expect(result.current.browseOnly).toBe(true);
  jest.mocked(savePreference).mockResolvedValueOnce({ villageId: 'new' });
  await act(async () => {
    await result.current.select('new');
  });
  await waitFor(() => expect(result.current.villageId).toBe('new'));
  expect(result.current.browseOnly).toBe(false);
  const prior = result.current;
  await act(async () => {
    client.setQueryData(meKey, account('b'));
  });
  await waitFor(() =>
    expect([result.current.actor, result.current.loading, result.current.villageId]).toEqual([
      'b',
      false,
      null,
    ]),
  );
  expect(await prior.select('wrong')).toBe(false);
  expect(savePreference).toHaveBeenCalledTimes(2);
  await unmount();
  client.clear();
});
