import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { Linking } from 'react-native';
import { type ContactPage, type PublicContact } from '../src/api/contacts';
import { ApiError, get } from '../src/api/http';
import { PublicContacts } from '../src/components/PublicContacts';
import i18n from '../src/i18n';
jest.mock('../src/api/http', () => ({ ...jest.requireActual('../src/api/http'), get: jest.fn() }));
const api = jest.mocked(get);
const iso = (delta: number) => new Date(Date.now() + delta).toISOString();
const office = (institution: string): PublicContact => ({
  contactId: 'synthetic-office',
  reviewedAt: iso(-86400000),
  contact: {
    category: 'school-office',
    institution,
    officeLandline: '+91-8577-' + '2'.padEnd(6, '0'),
    publicationBasis: 'institution-published-office-landline',
    sourceUrl: 'https://sample.gov.in/office',
    nextReviewAt: iso(86400000),
    expiresAt: iso(172800000),
  },
});
function page(items: PublicContact[], nextCursor: string | null = null): ContactPage {
  return { items, page: { hasMore: nextCursor !== null, nextCursor } };
}
async function mount() {
  const client = new QueryClient();
  const view = await render(
    <QueryClientProvider client={client}>
      <PublicContacts villageId="test-village" />
    </QueryClientProvider>,
  );
  return async () => {
    await view.unmount();
    client.clear();
  };
}
afterEach(async () => {
  api.mockReset();
  jest.restoreAllMocks();
  await i18n.changeLanguage('en');
});
it('uses the signed cursor verbatim, shows the official source, and fetches the previous page again', async () => {
  const first = office('Sample School'),
    last = office('Another School'),
    cursor = 'opaque+/=?';
  const link = jest.spyOn(Linking, 'openURL').mockResolvedValue(undefined);
  api
    .mockResolvedValueOnce(page([first], cursor))
    .mockResolvedValueOnce(page([last]))
    .mockResolvedValueOnce(page([]));
  const close = await mount();
  await screen.findByText(first.contact.institution);
  await fireEvent.press(
    screen.getByRole('link', { name: `Official source: ${first.contact.sourceUrl}` }),
  );
  expect(link).toHaveBeenCalledWith(first.contact.sourceUrl);
  expect(screen.getByText(/Independently reviewed:/)).toBeTruthy();
  await fireEvent.press(screen.getByRole('button', { name: 'Next contacts' }));
  await screen.findByText(last.contact.institution);
  expect(screen.queryByText(first.contact.institution)).toBeNull();
  await fireEvent.press(screen.getByRole('button', { name: 'Previous contacts' }));
  await screen.findByText('No current reviewed office contacts on this page.');
  const path = '/api/v1/villages/test-village/contacts?limit=10';
  expect(api.mock.calls.map((c) => c[0])).toEqual([
    path,
    `${path}&cursor=${encodeURIComponent(cursor)}`,
    path,
  ]);
  await close();
});
it('withholds the old page while reloading and after denial; retry can recover to an empty directory', async () => {
  const first = office('Sample Office');
  let rejectRead: (e: Error) => void = () => {};
  api
    .mockResolvedValueOnce(page([first]))
    .mockImplementationOnce(
      () =>
        new Promise((_, reject) => {
          rejectRead = reject;
        }),
    )
    .mockResolvedValueOnce(page([]));
  const close = await mount();
  await screen.findByText(first.contact.institution);
  await fireEvent.press(screen.getByRole('button', { name: 'Reload office contacts' }));
  await waitFor(() => expect(screen.queryByText(first.contact.institution)).toBeNull());
  await act(async () => rejectRead(new ApiError(404, { code: 'not_found' })));
  await screen.findByText('Contacts are unavailable for this village.');
  expect(screen.queryByRole('link')).toBeNull();
  await fireEvent.press(screen.getByRole('button', { name: 'Reload office contacts' }));
  await screen.findByText('No current reviewed office contacts on this page.');
  await close();
});
it.each(['sourceUrl', 'officeLandline', 'publicationBasis'] as const)(
  'does not show unsafe public field %s',
  async (field) => {
    const row = office('Never Display');
    row.contact[field] = {
      sourceUrl: 'https://sample.gov.in.invalid/office',
      officeLandline: 'private-number',
      publicationBasis: 'unreviewed',
    }[field];
    api.mockResolvedValue(page([row]));
    const close = await mount();
    await screen.findByText(
      'Could not confirm current contacts. Check your connection and reload.',
    );
    expect(screen.queryByText(row.contact.institution)).toBeNull();
    expect(screen.queryByRole('link')).toBeNull();
    await close();
  },
);
it('removes a listed office when its review becomes due without waiting for another GET', async () => {
  jest.useFakeTimers();
  try {
    const row = office('Temporary Office');
    row.contact.nextReviewAt = iso(10000);
    api.mockResolvedValue(page([row]));
    const close = await mount();
    await screen.findByText(row.contact.institution);
    await act(async () => {
      jest.advanceTimersByTime(10001);
    });
    expect(screen.queryByText(row.contact.institution)).toBeNull();
    expect(screen.getByText('No current reviewed office contacts on this page.')).toBeTruthy();
    expect(api).toHaveBeenCalledTimes(1);
    await close();
  } finally {
    jest.useRealTimers();
  }
});
