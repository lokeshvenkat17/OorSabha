import { useQuery } from '@tanstack/react-query';
import type { components, paths } from '@villora/api-client';
import type { Me } from './account';
import { ApiError, get, newIdempotencyKey, request, sessionWriteHeaders } from './http';

type Schema = components['schemas'];
export type TextItem = Schema['TextItem'];
type Page = Schema['PagedResultOfTextItem'];
export type Scope = { actor: string; signedInAt: string; villageId: string };
export const textKey = (s: Scope) =>
  ['session', 'community-text', s.actor, s.signedInAt, s.villageId] as const;
const root = '/api/v1/villages/{villageId}/posts' satisfies keyof paths;
function posts(s: Scope) {
  return root.replace('{villageId}', encodeURIComponent(s.villageId));
}
function list(s: Scope, parent?: string) {
  return parent ? `${posts(s)}/${encodeURIComponent(parent)}/comments` : posts(s);
}
export const categories = ['spam', 'abuse', 'unsafe', 'other'] as const;
export type Category = (typeof categories)[number];
// Do not publish or redisplay obvious phone numbers, email addresses or payment handles.
export const hasContact = (s: string) =>
  /[\w.+-]+@[\w.-]+|(?:\+?\p{Nd}[ ().-]*){10,}/u.test(s.normalize('NFKC'));
export const validBody = (body: string, max: number) =>
  body.trim().length > 0 &&
  body.length <= max &&
  !Array.from(body).some((c) => (c < ' ' && c !== '\n') || (c >= '\u007f' && c <= '\u009f')) &&
  !hasContact(body);

export function useTextPage(s: Scope, parent?: string, cursor: string | null = null) {
  return useQuery({
    queryKey: [...textKey(s), parent ?? null, cursor],
    gcTime: 0,
    retry: false,
    networkMode: 'always',
    refetchOnMount: 'always',
    queryFn: async ({ signal }) => {
      const data = await get<Page>(
        `${list(s, parent)}?limit=10${cursor ? `&cursor=${encodeURIComponent(cursor)}` : ''}`,
        { auth: true, signal },
      ).catch((error: unknown) => {
        // A denied refetch must replace previously cached text, not just hide it behind an error.
        if (error instanceof ApiError && [401, 403, 404].includes(error.status))
          return { denied: error.status };
        throw error;
      });
      if ('denied' in data) return data;
      if (
        !Array.isArray(data?.items) ||
        data.items.length > 10 ||
        typeof data.page?.hasMore !== 'boolean' ||
        (data.page.hasMore &&
          (typeof data.page.nextCursor !== 'string' ||
            !data.page.nextCursor ||
            data.page.nextCursor.length > 4096 ||
            data.page.nextCursor === cursor))
      )
        throw new Error('invalid_page');
      return {
        page: data.page,
        items: data.items.map((item) => {
          if (
            !item.id ||
            typeof item.body !== 'string' ||
            typeof item.isOwn !== 'boolean' ||
            typeof item.reacted !== 'boolean' ||
            !Number.isFinite(Date.parse(item.createdAt)) ||
            ![item.reactionCount, item.commentCount].every(
              (n) => Number.isSafeInteger(Number(n)) && Number(n) >= 0,
            )
          )
            throw new Error('invalid_item');
          // Keep unsafe content out of the query cache as well as the view.
          const { id, body, createdAt, editedAt, isOwn, commentCount, reactionCount, reacted } =
            item;
          return {
            id,
            body: hasContact(body) ? '' : body,
            createdAt,
            editedAt: editedAt ?? null,
            isOwn,
            commentCount,
            reactionCount,
            reacted,
          } satisfies TextItem;
        }),
      };
    },
  });
}

// The API takes a UUID (not the commerce Idempotency-Key header).
function uuid() {
  if (typeof globalThis.crypto?.randomUUID === 'function') return globalThis.crypto.randomUUID();
  const hex = newIdempotencyKey().slice(-32);
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-4${hex.slice(13, 16)}-${((parseInt(hex.charAt(16), 16) & 3) | 8).toString(16)}${hex.slice(17, 20)}-${hex.slice(20)}`;
}
export function createIntent() {
  let last: { payload: string; id: string } | undefined;
  return (payload: string) => {
    if (last?.payload !== payload) last = { payload, id: uuid() };
    return last.id;
  };
}
export type Command =
  | { kind: 'create'; parent?: string; input: Schema['CreateText'] }
  | { kind: 'edit'; parent?: string; id: string; input: Schema['EditText'] }
  | { kind: 'delete'; parent?: string; id: string }
  | { kind: 'report'; parent?: string; id: string; input: Schema['FileTextReport'] }
  | { kind: 'ack'; id: string; set: boolean };
export async function writeText(s: Scope, command: Command, signal: AbortSignal) {
  // Pin native bearer / web CSRF before verifying the actor. Do not renew and replay a write
  // under a different session. The server independently checks the relationship and target.
  const headers = await sessionWriteHeaders();
  if (!headers) throw new ApiError(401, { code: 'session_changed' });
  const options = { signal, boundHeaders: headers };
  const me = await get<Me>('/api/v1/me', options);
  if (me.id !== s.actor || me.signedInAt !== s.signedInAt || signal.aborted)
    throw new ApiError(401, { code: 'session_changed' });
  const collection = list(s, 'parent' in command ? command.parent : undefined);
  const target = 'id' in command ? `${collection}/${encodeURIComponent(command.id)}` : collection;
  const path =
    target + (command.kind === 'ack' ? '/reaction' : command.kind === 'report' ? '/reports' : '');
  const method =
    command.kind === 'delete' || (command.kind === 'ack' && !command.set)
      ? 'DELETE'
      : command.kind === 'edit' || command.kind === 'ack'
        ? 'PUT'
        : 'POST';
  const result = await request<Schema['ResourceReceipt'] | null>(method, path, {
    ...options,
    body: 'input' in command ? command.input : undefined,
  });
  if (!result.ok) throw new ApiError(result.status, result.problem);
  if (method === 'POST' ? result.status !== 200 || !result.data?.id : result.status !== 204)
    throw new Error('unconfirmed_write');
}
