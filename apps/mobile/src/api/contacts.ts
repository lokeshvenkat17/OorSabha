import type { components, paths } from '@villora/api-client';
import { useQuery } from '@tanstack/react-query';
import type { Lang } from '../i18n/languages';
import { get } from './http';

type Endpoint = paths['/api/v1/villages/{villageId}/contacts']['get'];
export type ContactPage = Endpoint['responses'][200]['content']['application/json'];
export type PublicContact = components['schemas']['PublicContact'];
const route = '/api/v1/villages/{villageId}/contacts' satisfies keyof paths;
export const officeCategories = [
  'school-office',
  'health-centre-office',
  'panchayat-office',
  'mandal-office',
] as const;
export function officeCategory(raw: string) {
  return officeCategories.find((k) => k === raw);
}
function officialSource(raw: string) {
  if (typeof raw !== 'string' || raw.length > 256 || !/^https:\/\/[a-zA-Z0-9./_-]+$/.test(raw))
    return false;
  try {
    return /\.(gov|nic)\.in$/.test(new URL(raw).hostname);
  } catch {
    return false;
  }
}
export function cutoff(row: PublicContact) {
  return Math.min(Date.parse(row.contact.nextReviewAt), Date.parse(row.contact.expiresAt));
}
export function usePublicContacts(villageId: string, lang: Lang, cursor?: string) {
  return useQuery({
    queryKey: ['public-office-contacts', villageId, lang, cursor ?? null],
    // Revalidate on return. A long-open page must be refreshed explicitly; do not poll the free API.
    staleTime: 5 * 60_000,
    retry: false,
    gcTime: 0,
    networkMode: 'always',
    refetchOnMount: 'always',
    refetchOnReconnect: 'always',
    queryFn: async ({ signal }) => {
      const query = { limit: 10, cursor } satisfies Endpoint['parameters']['query'];
      const search =
        `limit=${query.limit}` +
        (query.cursor ? `&cursor=${encodeURIComponent(query.cursor)}` : '');
      const page = await get<ContactPage>(
        `${route.replace('{villageId}', encodeURIComponent(villageId))}?${search}`,
        { language: lang, signal },
      );
      // No fallback to demo entries, earlier pages, arbitrary links, or private/mobile numbers.
      if (
        !Array.isArray(page?.items) ||
        page.items.length > query.limit ||
        typeof page.page?.hasMore !== 'boolean' ||
        (page.page.hasMore &&
          (!page.page.nextCursor ||
            typeof page.page.nextCursor !== 'string' ||
            page.page.nextCursor === cursor)) ||
        !page.items.every(
          (row) =>
            row?.contactId &&
            Number.isFinite(Date.parse(row.reviewedAt)) &&
            row.contact &&
            Number.isFinite(cutoff(row)) &&
            officeCategory(row.contact.category) &&
            row.contact.institution?.trim() &&
            /^\+91-8577-2\d{5}$/.test(row.contact.officeLandline) &&
            row.contact.publicationBasis === 'institution-published-office-landline' &&
            officialSource(row.contact.sourceUrl),
        )
      )
        throw new Error('invalid_contacts_response');
      return page;
    },
  });
}
