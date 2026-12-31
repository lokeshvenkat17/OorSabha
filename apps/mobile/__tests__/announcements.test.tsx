import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import type { ReactNode } from 'react';
import { current, ownKey, type Released, type Submission } from '../src/api/announcements';
import { ApiError, get, request, sessionWriteHeaders } from '../src/api/http';
import { CommunityParticipation } from '../src/components/CommunityParticipation';
import { MyNotices } from '../src/components/MyNotices';
import { windowInstant } from '../src/components/NoticeEditor';
import { PublishedNotices } from '../src/components/PublishedNotices';
import i18n from '../src/i18n';

const mockPush = jest.fn();
jest.mock('expo-router', () => ({
  useRouter: () => ({ push: mockPush }),
  useIsFocused: () => true,
}));
jest.mock('../src/api/http', () => ({
  ...jest.requireActual('../src/api/http'),
  get: jest.fn(),
  request: jest.fn(),
  sessionWriteHeaders: jest.fn(),
}));
jest.mock('../src/state/VillageContext', () => ({ useVillageContext: () => mockCtx }));
jest.mock('../src/state/useSelectedVillage', () => ({
  useSelectedVillage: () => ({ id: mockCtx.villageId, name: { en: 'Sample village' } }),
}));
const scope = { actor: 'actor-a', signedInAt: 'today', villageId: 'village-a' };
let mockCtx = { ...scope, browseOnly: false, error: false, loading: false };
const api = jest.mocked(get),
  write = jest.mocked(request),
  root = '/api/v1/villages/village-a/announcements';
const fields = {
  title: 'Canal schedule',
  body: 'Work begins on Monday.',
  language: 'en',
  effectiveAt: null,
  expiresAt: null,
};
const draft: Submission = {
  fields,
  source: 'resident-submission',
  id: '10000000-0000-4000-8000-000000000001',
  createdAt: '2026-01-01T00:00:00Z',
  status: 'draft',
  rejectionReason: null,
  version: 1,
};
const release: Released = {
  fields,
  source: 'resident-submission',
  id: '20000000-0000-4000-8000-000000000002',
  publishedAt: draft.createdAt,
  status: 'published',
};
const page = (items: unknown[], nextCursor: string | null = null) => ({
  items,
  page: { hasMore: !!nextCursor, nextCursor },
});
const me = { id: scope.actor, signedInAt: scope.signedInAt };
const press = async (name: string) => fireEvent.press(await screen.findByRole('button', { name }));
let client: QueryClient;
const tree = (el: ReactNode) => <QueryClientProvider client={client}>{el}</QueryClientProvider>;
beforeEach(async () => {
  jest.clearAllMocks();
  api.mockReset();
  write.mockReset();
  jest.mocked(sessionWriteHeaders).mockResolvedValue({ 'X-CSRF-Token': 'test' });
  client = new QueryClient();
  mockCtx = { ...scope, browseOnly: false, error: false, loading: false };
  await i18n.changeLanguage('en');
});
afterEach(() => {
  client.clear();
  jest.useRealTimers();
});

it('offers Post and Announcement, not Event, and retains a draft and its UUID until confirmed', async () => {
  let saved = false;
  api.mockImplementation(async (url) =>
    url === '/api/v1/me' ? me : page(saved && url.includes('/mine') ? [draft] : []),
  );
  write
    .mockResolvedValueOnce({ ok: false, status: 0, problem: { code: 'network_error' } })
    .mockImplementation(async () => {
      saved = true;
      return { ok: true, status: 200, data: { id: draft.id, status: 'draft', version: 1 } };
    });
  await render(tree(<CommunityParticipation compose />));
  expect(screen.queryByRole('button', { name: 'Event' })).toBeNull();
  await press('Announcement');
  await press('New private draft');
  await fireEvent.changeText(screen.getByLabelText(i18n.t('notice.title')), fields.title);
  await fireEvent.changeText(screen.getByLabelText(i18n.t('notice.body')), fields.body);
  await press('Save private draft');
  await screen.findByText(/No response/);
  expect(screen.getByDisplayValue(fields.title)).toBeTruthy();
  await press('Save private draft');
  await screen.findByText(fields.title);
  expect(write.mock.calls.map((c) => c.slice(0, 2))).toEqual([
    ['POST', root],
    ['POST', root],
  ]);
  const body = write.mock.calls[0]?.[2]?.body;
  expect(body).toEqual({ fields, requestId: expect.stringMatching(/^[0-9a-f-]{36}$/i) });
  expect(write.mock.calls[1]?.[2]?.body).toEqual(body);
  expect(screen.queryByRole('button', { name: 'Publish announcement' })).toBeNull();
});
it('localizes rejection reason and sends only allowed versioned transitions', async () => {
  await i18n.changeLanguage('te');
  let row = {
    ...draft,
    status: 'rejected',
    version: 3,
    rejectionReason: 'unclear' as string | null,
  };
  api.mockImplementation(async (url) => (url === '/api/v1/me' ? me : page([row])));
  write.mockImplementation(async (method, url) => {
    row = {
      ...row,
      version: row.version + 1,
      status: method === 'PUT' ? 'draft' : url.endsWith('/submit') ? 'submitted' : 'cancelled',
      rejectionReason: null,
    };
    return {
      ok: true,
      status: 200,
      data: { id: row.id, status: row.status, version: row.version },
    };
  });
  await render(tree(<MyNotices scope={scope} />));
  await screen.findByText(i18n.t('notice.reason', { reason: i18n.t('notice.reasons.unclear') }));
  expect(screen.queryByRole('button', { name: i18n.t('notice.submit') })).toBeNull();
  await press(i18n.t('notice.edit'));
  await press(i18n.t('notice.save'));
  await press(i18n.t('notice.submit'));
  await screen.findByText(new RegExp(i18n.t('notice.status.submitted')));
  await press(i18n.t('notice.cancel'));
  expect(write).toHaveBeenCalledTimes(2);
  await press(i18n.t('notice.confirmCancel'));
  await screen.findByText(new RegExp(i18n.t('notice.status.cancelled')));
  expect(write.mock.calls.map(([m, u, o]) => [m, u, o?.body])).toEqual([
    ['PUT', root + '/' + draft.id + '', { expectedVersion: 3, fields }],
    ['POST', root + '/' + draft.id + '/submit', { expectedVersion: 4 }],
    ['POST', root + '/' + draft.id + '/cancel', { expectedVersion: 5 }],
  ]);
  expect(screen.queryByRole('button', { name: i18n.t('notice.cancel') })).toBeNull();
});
it('uses opaque private cursors and drops private rows when access is denied', async () => {
  const cursor = 'opaque+/=?';
  let denied = false;
  api.mockImplementation(async (url) => {
    if (url === '/api/v1/me') return me;
    if (denied) throw new ApiError(404, { code: 'not_found' });
    return url.includes('cursor=')
      ? page([{ ...draft, fields: { ...fields, title: 'Past submission' } }])
      : page([draft], cursor);
  });
  await render(tree(<MyNotices scope={scope} />));
  await press('Next page');
  await screen.findByText('Past submission');
  expect(
    api.mock.calls.some(
      ([url]) => url === root + '/mine?limit=10&cursor=' + encodeURIComponent(cursor),
    ),
  ).toBe(true);
  denied = true;
  await press('Refresh announcements');
  await screen.findByText(i18n.t('notice.unavailable'));
  expect(screen.queryByText('Past submission')).toBeNull();
  expect(JSON.stringify(client.getQueriesData({ queryKey: ownKey(scope) }))).not.toContain(
    'Past submission',
  );
});
it('never dispatches after a session switch and resets forms when the village changes', async () => {
  let actor = me.id;
  api.mockImplementation(async (url) =>
    url === '/api/v1/me' ? { ...me, id: actor } : page([draft]),
  );
  const view = await render(tree(<MyNotices scope={scope} />));
  await press('New private draft');
  await fireEvent.changeText(screen.getByLabelText(i18n.t('notice.title')), 'Private input');
  await view.rerender(tree(<MyNotices scope={{ ...scope, villageId: 'other' }} />));
  await screen.findByText(fields.title);
  expect(screen.queryByDisplayValue('Private input')).toBeNull();
  actor = 'other';
  await press('Submit for review');
  await screen.findByText(i18n.t('notice.unavailable'));
  expect(write).not.toHaveBeenCalled();
  expect(screen.queryByText(fields.title)).toBeNull();
});
it('refreshes after a conflict and never automatically replays the action with a new version', async () => {
  let row = { ...draft };
  api.mockImplementation(async (url) => (url === '/api/v1/me' ? me : page([row])));
  write.mockImplementation(async () => {
    row = { ...draft, status: 'submitted', version: 2 };
    return { ok: false, status: 409, problem: { code: 'stale_version' } };
  });
  await render(tree(<MyNotices scope={scope} />));
  await press('Submit for review');
  await screen.findByText(i18n.t('notice.conflict'));
  await screen.findByText(/Submitted for review ·/);
  expect(write).toHaveBeenCalledTimes(1);
  expect(screen.queryByRole('button', { name: 'Submit for review' })).toBeNull();
});
it('opens the public page cursor, revalidates detail, and never falls back to private or cached text', async () => {
  const cursor = 'opaque+/=';
  api
    .mockResolvedValueOnce(page([release], cursor))
    .mockResolvedValueOnce(
      page([
        {
          ...release,
          id: '30000000-0000-4000-8000-000000000003',
          fields: { ...fields, title: 'Second page' },
        },
      ]),
    )
    .mockResolvedValueOnce(page([]));
  const view = await render(tree(<PublishedNotices village={scope.villageId} />));
  await press('Next page');
  await press(i18n.t('a11y.viewDetails', { title: 'Second page' }));
  expect(mockPush).toHaveBeenCalledWith({
    pathname: '/announcement/[id]',
    params: { id: '30000000-0000-4000-8000-000000000003', cursor },
  });
  await view.rerender(
    tree(
      <PublishedNotices
        village={scope.villageId}
        detail="30000000-0000-4000-8000-000000000003"
        fromCursor={cursor}
      />,
    ),
  );
  await screen.findByText(i18n.t('notice.unavailable'));
  expect(screen.queryByText('Second page')).toBeNull();
  expect(api.mock.calls.map(([u]) => u)).toEqual([
    root + '?limit=10',
    root + '?limit=10&cursor=' + encodeURIComponent(cursor),
    root + '?limit=10&noticeId=30000000-0000-4000-8000-000000000003',
  ]);
});
it('removes an expired release on an open page and excludes unpublished or future releases', async () => {
  jest.useFakeTimers();
  const start = Date.now();
  const expiresAt = new Date(start + 5000).toISOString();
  api.mockResolvedValue(page([{ ...release, fields: { ...fields, expiresAt } }]));
  await render(tree(<PublishedNotices village={scope.villageId} highlights />));
  await screen.findByText(fields.title);
  await act(async () => {
    jest.advanceTimersByTime(5100);
  });
  await waitFor(() => expect(screen.queryByText(fields.title)).toBeNull());
  expect(current({ ...release, status: 'approved' }, start)).toBe(false);
  expect(current({ ...release, fields: { ...fields, effectiveAt: expiresAt } }, start)).toBe(false);
});
it('parses optional Indian local times without changing an existing precise instant', () => {
  expect(windowInstant('')).toBeNull();
  expect(windowInstant('2028-02-30 15:15')).toBeUndefined();
  expect(windowInstant('2028-02-29 15:15')).toBe('2028-02-29T09:45:00.000Z');
  expect(windowInstant('2028-02-29 15:15', '2028-02-29T09:45:59.123456Z')).toBe(
    '2028-02-29T09:45:59.123456Z',
  );
});
