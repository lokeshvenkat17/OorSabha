import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import {
  createIntent,
  textKey,
  type Scope,
  type TextItem,
  validBody,
} from '../src/api/communityText';
import { ApiError, get, request, sessionWriteHeaders } from '../src/api/http';
import { clearSessionCache } from '../src/api/useSignOut';
import { CommunityParticipation } from '../src/components/CommunityParticipation';
import i18n from '../src/i18n';

jest.mock('expo-router', () => ({ useRouter: () => ({ push: jest.fn(), navigate: jest.fn() }) }));
jest.mock('../src/api/http', () => ({
  ...jest.requireActual('../src/api/http'),
  get: jest.fn(),
  request: jest.fn(),
  sessionWriteHeaders: jest.fn(),
}));
jest.mock('../src/state/VillageContext', () => ({ useVillageContext: () => mockCtx }));
jest.mock('../src/state/useSelectedVillage', () => ({
  useSelectedVillage: () => ({ id: mockCtx.villageId, name: { en: 'Example village' } }),
}));
const scope: Scope = { actor: 'first', villageId: 'one', signedInAt: 'today' };
let mockCtx = { ...scope, browseOnly: false, loading: false, error: false, retry: jest.fn() };
const api = jest.mocked(get),
  write = jest.mocked(request);
const posts = '/api/v1/villages/one/posts';
const own: TextItem = {
  id: 'p',
  isOwn: true,
  body: 'Village meeting',
  createdAt: '2027-01-01T00:00:00Z',
  editedAt: null,
  commentCount: 0,
  reactionCount: 0,
  reacted: false,
};
function page(items: TextItem[], nextCursor: string | null = null) {
  return { items, page: { hasMore: !!nextCursor, nextCursor } };
}
const success = { ok: true as const, status: 204, data: null };
const receipt = {
  ok: true as const,
  status: 200,
  data: { id: '11111111-1111-4111-8111-111111111111' },
};
let client: QueryClient;
async function mount(compose = false) {
  const tree = () => (
    <QueryClientProvider client={client}>
      <CommunityParticipation compose={compose} />
    </QueryClientProvider>
  );
  const view = await render(tree());
  return { ...view, update: () => view.rerender(tree()) };
}
const press = async (name: string) => fireEvent.press(await screen.findByRole('button', { name }));
const bodyField = 'Post text (up to 2,000 characters)';
beforeEach(async () => {
  jest.clearAllMocks();
  client = new QueryClient();
  mockCtx = { ...scope, browseOnly: false, loading: false, error: false, retry: jest.fn() };
  jest.mocked(sessionWriteHeaders).mockResolvedValue({ 'X-CSRF-Token': 'test-context' });
  api.mockImplementation(async (url) =>
    url === '/api/v1/me' ? { id: scope.actor, signedInAt: scope.signedInAt } : page([]),
  );
  write.mockImplementation(async (method) => (method === 'POST' ? receipt : success));
  await i18n.changeLanguage('en');
});
afterEach(() => client.clear());

it('does not request private content for signed-out or browse-only accounts', async () => {
  mockCtx.actor = '';
  const view = await mount(true);
  await screen.findByText('Sign in to read and take part in village discussions.');
  mockCtx = { ...mockCtx, actor: 'first', browseOnly: true };
  await view.update();
  await screen.findByText(/Browsing alone does not give access/);
  expect(api).not.toHaveBeenCalled();
  expect(screen.queryByLabelText(bodyField)).toBeNull();
});
it('uses opaque feed cursors, visible ownership, and refuses stale content after denial', async () => {
  const cursor = 'opaque+/=?';
  api
    .mockResolvedValueOnce(page([own], cursor))
    .mockResolvedValueOnce(page([{ ...own, id: 'two', body: 'Other post', isOwn: false }]))
    .mockRejectedValueOnce(new ApiError(404, { code: 'not_found' }))
    .mockResolvedValueOnce(page([]));
  await mount();
  await screen.findByText('By You');
  await press('Next posts');
  await screen.findByText('By Community member');
  expect(screen.queryByText(own.body)).toBeNull();
  expect(screen.queryByRole('button', { name: 'Edit post' })).toBeNull();
  expect(api.mock.calls[1]?.[0]).toBe(`${posts}?limit=10&cursor=${encodeURIComponent(cursor)}`);
  await press('Refresh posts');
  await screen.findByText('This discussion is unavailable or you no longer have access.');
  expect(screen.queryByText('Other post')).toBeNull();
  expect(JSON.stringify(client.getQueriesData({ queryKey: textKey(scope) }))).not.toContain(
    'Other post',
  );
  await press('Try again');
  await screen.findByText('No posts here yet.');
});
it('publishes once per intent, retains text and UUID after an unconfirmed response, and never writes the actor', async () => {
  write.mockResolvedValueOnce({ ok: false, status: 0, problem: { code: 'network_error' } });
  await mount(true);
  await fireEvent.changeText(await screen.findByLabelText(bodyField), '  Share the agenda  ');
  await press('Publish post');
  await screen.findByText(/No response/);
  expect(screen.getByDisplayValue('  Share the agenda  ')).toBeTruthy();
  await press('Publish post');
  await screen.findByText('Published in this village.');
  const first = write.mock.calls[0]!,
    retry = write.mock.calls[1]!;
  expect(first[0]).toBe('POST');
  expect(first[1]).toBe(posts);
  expect(retry[2]?.body).toEqual(first[2]?.body);
  expect(first[2]?.body).toEqual({
    body: 'Share the agenda',
    requestId: expect.stringMatching(
      /^[\da-f]{8}-[\da-f]{4}-4[\da-f]{3}-[89ab][\da-f]{3}-[\da-f]{12}$/i,
    ),
  });
  expect(first[2]?.boundHeaders).toEqual({ 'X-CSRF-Token': 'test-context' });
  await fireEvent.changeText(screen.getByLabelText(bodyField), 'Share the agenda');
  await press('Publish post');
  await waitFor(() => expect(write).toHaveBeenCalledTimes(3));
  expect(write.mock.calls[2]?.[2]?.body).not.toEqual(first[2]?.body);
});
it('toggles the server acknowledgement, edits own text, and confirms deletion', async () => {
  let item: TextItem | undefined = { ...own };
  api.mockImplementation(async (url) =>
    url === '/api/v1/me'
      ? { id: scope.actor, signedInAt: scope.signedInAt }
      : page(item ? [item] : []),
  );
  write.mockImplementation(async (method, url, options) => {
    if (!item) throw Error('missing item');
    if (url.endsWith('/reaction')) {
      item = { ...item, reacted: method === 'PUT', reactionCount: method === 'PUT' ? 1 : 0 };
      expect(options?.body).toBeUndefined();
    } else if (method === 'PUT') item = { ...item, body: (options?.body as { body: string }).body };
    else item = undefined;
    return success;
  });
  await mount();
  await press('Acknowledge · 0');
  await press('Remove acknowledgement · 1');
  await press('Edit post');
  await fireEvent.changeText(
    screen.getByLabelText('Edit post text (up to 2,000 characters)'),
    'Edited agenda',
  );
  await press('Save changes');
  await screen.findByText('Edited agenda');
  await press('Delete post');
  expect(write).toHaveBeenCalledTimes(3);
  await press('Confirm deletion');
  await screen.findByText('No posts here yet.');
  expect(write.mock.calls.map(([method, path]) => [method, path])).toEqual([
    ['PUT', posts + '/p/reaction'],
    ['DELETE', posts + '/p/reaction'],
    ['PUT', posts + '/p'],
    ['DELETE', posts + '/p'],
  ]);
});
it('supports own comment creation, edit, delete and private reports on another author’s comment', async () => {
  const path = posts + '/p/comments';
  let replies: TextItem[] = [{ ...own, id: 'c1', body: 'Another comment', isOwn: false }];
  api.mockImplementation(async (url) =>
    url === '/api/v1/me'
      ? { id: scope.actor, signedInAt: scope.signedInAt }
      : url.startsWith(path)
        ? page(replies)
        : page([{ ...own, commentCount: replies.length }]),
  );
  write.mockImplementation(async (method, url, options) => {
    if (url === path)
      replies = [{ ...own, id: 'c2', body: (options?.body as { body: string }).body }, ...replies];
    if (url === path + '/c2' && method === 'PUT')
      replies = replies.map((i) => (i.id === 'c2' ? { ...i, body: 'Edited comment' } : i));
    if (url === path + '/c2' && method === 'DELETE') replies = replies.filter((i) => i.id !== 'c2');
    return method === 'POST' ? receipt : success;
  });
  await mount();
  await press('Comments: 1');
  const field = 'Comment text (up to 1,000 characters)';
  await fireEvent.changeText(await screen.findByLabelText(field), 'My comment');
  await press('Publish comment');
  await screen.findByText('My comment');
  await press('Edit comment');
  await fireEvent.changeText(
    screen.getByLabelText('Edit comment text (up to 1,000 characters)'),
    'Edited comment',
  );
  await press('Save changes');
  await screen.findByText('Edited comment');
  await press('Delete comment');
  await press('Confirm deletion');
  await waitFor(() => expect(screen.queryByText('Edited comment')).toBeNull());
  await press('Report privately');
  await press('Unsafe content');
  write.mockResolvedValueOnce({ ok: false, status: 0, problem: { code: 'network_error' } });
  await press('Send private report');
  await screen.findByText(/No response/);
  await press('Send private report');
  await screen.findByText('Report sent to the review team.');
  const report = write.mock.calls.at(-1)!;
  expect(report[1]).toBe(path + '/c1/reports');
  expect(report[2]?.body).toEqual({ category: 'unsafe', requestId: expect.any(String) });
  expect(report[2]?.body).toEqual(write.mock.calls.at(-2)?.[2]?.body);
});
it('does not submit after an actor switch during preflight, clears drafts and evicts old partitions', async () => {
  const view = await mount(true);
  await fireEvent.changeText(await screen.findByLabelText(bodyField), 'Private draft');
  api.mockImplementation(async (url) =>
    url === '/api/v1/me' ? { id: 'second', signedInAt: 'later' } : page([]),
  );
  await press('Publish post');
  await screen.findByText('Sign in to read and take part in village discussions.');
  expect(write).not.toHaveBeenCalled();
  mockCtx = { ...mockCtx, actor: 'second', signedInAt: 'later', villageId: 'two' };
  await view.update();
  await screen.findByLabelText(bodyField);
  expect(screen.queryByDisplayValue('Private draft')).toBeNull();
  await waitFor(() =>
    expect(client.getQueryCache().findAll({ queryKey: textKey(scope) })).toHaveLength(0),
  );
  await view.unmount();
  await clearSessionCache(client);
  expect(client.getQueryCache().findAll({ queryKey: ['session', 'community-text'] })).toHaveLength(
    0,
  );
});
it('hides contact details in server content, rejects them in writes, and uses Telugu action labels', async () => {
  const privateText = 'Address: test@example.invalid';
  api.mockResolvedValue(page([{ ...own, body: privateText }]));
  await i18n.changeLanguage('te');
  await mount();
  await screen.findByText(i18n.t('participation.withheld'));
  expect(screen.queryByText(privateText)).toBeNull();
  expect(JSON.stringify(client.getQueriesData({ queryKey: textKey(scope) }))).not.toContain(
    privateText,
  );
  await press(i18n.t('participation.edit'));
  await fireEvent.changeText(screen.getByLabelText(i18n.t('participation.editBody')), privateText);
  await press(i18n.t('participation.save'));
  expect(write).not.toHaveBeenCalled();
});
it('uses a new request ID for a changed intent and validates both length limits and plain text', () => {
  const next = createIntent();
  const initial = next('one');
  expect(next('one')).toBe(initial);
  expect(next('two')).not.toBe(initial);
  expect(validBody('అ', 1000)).toBe(true);
  for (const invalid of ['  ', 'x\ty', '+91 00000 00000', 'person@bank', 'a'.repeat(1001)])
    expect(validBody(invalid, 1000)).toBe(false);
});
it('drops the previous village form and aborts a pending preflight before dispatching a write', async () => {
  const view = await mount(true);
  let release: (() => void) | undefined;
  const preflight = new Promise<void>((resolve) => {
    release = resolve;
  });
  api.mockImplementation(async (url) => {
    if (url !== '/api/v1/me') return page([]);
    await preflight;
    return { id: scope.actor, signedInAt: scope.signedInAt };
  });
  await fireEvent.changeText(await screen.findByLabelText(bodyField), 'Only for the first village');
  await press('Publish post');
  await screen.findByText('Waiting for confirmation…');
  const signal = api.mock.calls.find(([url]) => url === '/api/v1/me')?.[1]?.signal;
  mockCtx = { ...mockCtx, villageId: 'another' };
  await view.update();
  expect(signal?.aborted).toBe(true);
  release?.();
  await screen.findByLabelText(bodyField);
  expect(screen.queryByDisplayValue('Only for the first village')).toBeNull();
  await waitFor(() =>
    expect(client.getQueryCache().findAll({ queryKey: textKey(scope) })).toHaveLength(0),
  );
  expect(write).not.toHaveBeenCalled();
});
it('never marks a missing create receipt as success and can retry the same intent', async () => {
  write.mockResolvedValueOnce(success);
  await mount(true);
  await fireEvent.changeText(await screen.findByLabelText(bodyField), 'Confirm the receipt');
  await press('Publish post');
  await screen.findByText('The request could not be completed. Try again.');
  expect(screen.queryByText('Published in this village.')).toBeNull();
  await press('Publish post');
  await screen.findByText('Published in this village.');
  expect(write.mock.calls[0]?.[2]?.body).toEqual(write.mock.calls[1]?.[2]?.body);
});
