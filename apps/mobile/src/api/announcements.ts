import { useQuery } from '@tanstack/react-query';
import type { components, paths } from '@villora/api-client';
import { isLang } from '../i18n/languages';
import type { Me } from './account';
import { validBody, type Scope } from './communityText';
import { ApiError, get, isWeb, request, sessionWriteHeaders } from './http';

type Schema = components['schemas'];
export type NoticeFields = Schema['NoticeFields'];
export type Submission = Schema['SubmissionItem'];
export type Released = Schema['ReleasedItem'];
const root = '/api/v1/villages/{villageId}/announcements' satisfies keyof paths;
const isId = (id: unknown): id is string =>
  typeof id === 'string' && /^[a-f\d]{8}(?:-[a-f\d]{4}){3}-[a-f\d]{12}$/i.test(id);
const path = (v: string) => root.replace('{villageId}', encodeURIComponent(v));
export const ownKey = (s: Scope) =>
  ['session', 'announcements', s.actor, s.signedInAt, s.villageId] as const;
export const statuses = [
  'draft',
  'submitted',
  'approved',
  'rejected',
  'cancelled',
  'published',
  'archived',
] as const;
export const reasons = ['inaccurate', 'unclear', 'out-of-scope', 'private-information'] as const;
const options = {
  retry: false,
  gcTime: 0,
  networkMode: 'always',
  refetchOnMount: 'always',
} as const;
const limit = 10;
export const validCursor = (c: unknown): c is string =>
  typeof c === 'string' && c.length > 0 && c.length <= 4096;
const query = (cursor?: string) =>
  `?limit=${limit}${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ''}`;
function validPage(p: Schema['PageInfo'], cursor?: string) {
  return (
    typeof p?.hasMore === 'boolean' &&
    (!p.hasMore || (validCursor(p.nextCursor) && p.nextCursor !== cursor))
  );
}
function validFields(f: NoticeFields) {
  return (
    isLang(f?.language) &&
    typeof f.title === 'string' &&
    validBody(f.title, 160) &&
    typeof f.body === 'string' &&
    validBody(f.body, 2000) &&
    [f.effectiveAt, f.expiresAt].every((at) => at === null || Number.isFinite(Date.parse(at)))
  );
}
export function current(row: Released, now: number) {
  return (
    row.status === 'published' &&
    (row.fields.effectiveAt === null || Date.parse(row.fields.effectiveAt) <= now) &&
    (row.fields.expiresAt === null || Date.parse(row.fields.expiresAt) > now)
  );
}
export function useReleased(village: string, cursor?: string, detail?: string) {
  return useQuery({
    ...options,
    queryKey: ['published-announcements', village, cursor ?? null, detail ?? null],
    queryFn: async ({ signal }) => {
      const data = await get<Schema['PagedResultOfReleasedItem']>(
        path(village) +
          query(detail ? undefined : cursor) +
          (detail ? `&noticeId=${encodeURIComponent(detail)}` : ''),
        {
          signal,
        },
      );
      if (
        !Array.isArray(data?.items) ||
        data.items.length > limit ||
        !validPage(data.page, cursor) ||
        !data.items.every(
          (r) =>
            isId(r?.id) &&
            r.source === 'resident-submission' &&
            r.status === 'published' &&
            validFields(r.fields) &&
            Number.isFinite(Date.parse(r.publishedAt)),
        )
      )
        throw Error('invalid_page');
      return data;
    },
  });
}
// Pin the session before private reads as well as writes; never replay with another account's credentials.
async function bound(s: Scope, signal: AbortSignal) {
  const boundHeaders = await sessionWriteHeaders();
  if (!boundHeaders) throw new ApiError(401, { code: 'session_changed' });
  const opts = { boundHeaders, signal };
  await assertSession(s, opts);
  return opts;
}
async function assertSession(
  s: Scope,
  opts: { boundHeaders: Record<string, string>; signal: AbortSignal },
) {
  const me = await get<Me>('/api/v1/me', opts);
  if (me.id !== s.actor || me.signedInAt !== s.signedInAt || opts.signal.aborted)
    throw new ApiError(401, { code: 'session_changed' });
}
export function useMine(s: Scope, cursor?: string) {
  return useQuery({
    ...options,
    // A reconnect must not unmount an unconfirmed editor or discard its request ID.
    // Returning to the screen remounts the query. The user can also reload history explicitly.
    refetchOnReconnect: false,
    refetchOnWindowFocus: false,
    queryKey: [...ownKey(s), cursor ?? null],
    queryFn: async ({ signal }) => {
      try {
        const opts = await bound(s, signal);
        const data = await get<Schema['PagedResultOfSubmissionItem']>(
          path(s.villageId) + '/mine' + query(cursor),
          opts,
        );
        if (
          !Array.isArray(data?.items) ||
          data.items.length > limit ||
          !validPage(data.page, cursor) ||
          !data.items.every(
            (r) =>
              isId(r?.id) &&
              statuses.some((status) => status === r.status) &&
              Number.isSafeInteger(r.version) &&
              Number(r.version) > 0 &&
              validFields(r.fields) &&
              Number.isFinite(Date.parse(r.createdAt)),
          )
        )
          throw Error('invalid_page');
        // GETs use the live HttpOnly cookie on web, so verify the actor again before caching.
        if (isWeb) await assertSession(s, opts);
        return data;
      } catch (error) {
        if (error instanceof ApiError && [401, 403, 404].includes(error.status))
          return { denied: error.status };
        throw error;
      }
    },
  });
}
export type NoticeWrite =
  | { kind: 'create'; input: Schema['CreateNotice'] }
  | { kind: 'edit'; id: string; input: Schema['EditNotice'] }
  | { kind: 'submit' | 'cancel'; id: string; input: Schema['NoticeVersion'] };
export async function writeNotice(s: Scope, command: NoticeWrite, signal: AbortSignal) {
  const opts = await bound(s, signal);
  const target =
    path(s.villageId) +
    ('id' in command ? `/${encodeURIComponent(command.id)}` : '') +
    (command.kind === 'submit' || command.kind === 'cancel' ? `/${command.kind}` : '');
  const r = await request<Schema['NoticeReceipt']>(
    command.kind === 'edit' ? 'PUT' : 'POST',
    target,
    { ...opts, body: command.input },
  );
  if (!r.ok) throw new ApiError(r.status, r.problem);
  const expected = { edit: 'draft', submit: 'submitted', cancel: 'cancelled' };
  if (
    r.status !== 200 ||
    !isId(r.data?.id) ||
    Number(r.data.version) <= 0 ||
    !Number.isSafeInteger(r.data.version) ||
    !statuses.some((v) => v === r.data.status) ||
    ('id' in command &&
      (r.data.id !== command.id ||
        r.data.status !== expected[command.kind] ||
        r.data.version !== Number(command.input.expectedVersion) + 1))
  )
    throw Error('unconfirmed_write');
}
