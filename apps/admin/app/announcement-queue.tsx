'use client';
import { useQuery } from '@tanstack/react-query';
import type { components } from '@villora/api-client';
import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { announcementCopy } from './announcement-copy';
import { sessionClient, staffPostOptions } from './session';
import type { DetailProps } from './workspace';
import { workspaceCopy } from './workspace-copy';

const route = '/api/v1/admin/workspace/villages/{villageId}/announcements';
type Props = DetailProps & { villageName: string };
type Row = components['schemas']['SubmissionItem'];
type Receipt = components['schemas']['NoticeReceipt'];
const outcomes = {
  approve: 'approved',
  reject: 'rejected',
  publish: 'published',
  archive: 'archived',
} as const;
type Action = keyof typeof outcomes;
type Selection = { row: Row; action: Action };
type Result = 'saved' | 'conflict' | 'unknown';
function subscribe(notify: () => void) {
  window.addEventListener('online', notify);
  window.addEventListener('offline', notify);
  return () => {
    window.removeEventListener('online', notify);
    window.removeEventListener('offline', notify);
  };
}
function expired(row: Row) {
  return row.fields.expiresAt !== null && !(Date.parse(row.fields.expiresAt) > Date.now());
}
function actions(row: Row): Action[] {
  switch (row.status) {
    case 'submitted':
      return ['approve', 'reject'];
    case 'approved':
      return expired(row) ? [] : ['publish'];
    case 'published':
      return ['archive'];
    default:
      return [];
  }
}
function Details({ row, lang }: { row: Row; lang: Props['lang'] }) {
  const t = announcementCopy[lang];
  const status = row.status;
  return (
    <>
      <h4 lang={row.fields.language} dir="auto">
        {row.fields.title}
      </h4>
      <p lang={row.fields.language} dir="auto" style={{ whiteSpace: 'pre-wrap' }}>
        {row.fields.body}
      </p>
      {(status === 'submitted' || status === 'approved' || status === 'published') && (
        <p>
          {t[status]} · {workspaceCopy[lang].version} {row.version}
        </p>
      )}
      {(['effectiveAt', 'expiresAt'] as const).map((key) => {
        const at = row.fields[key];
        return (
          at && (
            <p key={key}>
              {key === 'effectiveAt' ? t.start : t.end}:{' '}
              <time dateTime={at}>
                {new Date(at).toLocaleString(`${lang}-IN`, { timeZone: 'Asia/Kolkata' })} IST
              </time>
            </p>
          )
        );
      })}
      {expired(row) && <p>{t.expired}</p>}
      {row.rejectionReason && Object.hasOwn(t.notes, row.rejectionReason) && (
        <p>
          {t.note}: {t.notes[row.rejectionReason as keyof typeof t.notes]}
        </p>
      )}
    </>
  );
}
export function AnnouncementQueue(props: Props) {
  const [open, toggle] = useState(false);
  const t = announcementCopy[props.lang];
  return (
    <section aria-labelledby="announcements-title">
      <h3 id="announcements-title">
        {t.title}: {props.villageName}
      </h3>
      <button aria-expanded={open} disabled={props.blocked} onClick={() => toggle(!open)}>
        {open ? t.close : t.open}
      </button>
      {open && <Queue {...props} />}
    </section>
  );
}
function Queue(props: Props) {
  const { actor, villageId, lang, lostScope } = props;
  const t = announcementCopy[lang];
  const online = useSyncExternalStore(
    subscribe,
    () => navigator.onLine,
    () => true,
  );
  const [cursor, page] = useState<string>();
  const [revision, refresh] = useState(0);
  const [selection, select] = useState<Selection | null>(null);
  const [message, say] = useState<Result | null>(null);
  // The public list has no versions. Only a successful staff publish receipt can supply an archive version.
  const [recent, remember] = useState<Row | null>(null);
  const summary = useRef<HTMLParagraphElement>(null);
  const list = useQuery({
    queryKey: ['workspace', actor, villageId, 'announcement-review', cursor ?? null, revision],
    retry: false,
    gcTime: 0,
    networkMode: 'always',
    enabled: online && !selection,
    queryFn: async ({ signal }) => {
      const api = sessionClient(),
        options = {
          signal: AbortSignal.any([signal, AbortSignal.timeout(15000)]),
          params: { path: { villageId } },
        };
      const [queue, count] = await Promise.all([
        api.GET(route, { ...options, params: { ...options.params, query: { limit: 10, cursor } } }),
        api.GET(`${route}/count`, options),
      ]);
      for (const response of [queue.response, count.response]) {
        if (!signal.aborted && [401, 403, 404].includes(response.status)) {
          lostScope(response.status);
          throw new Error('unavailable');
        }
      }
      if (!queue.data || !count.data || (queue.data.page.hasMore && !queue.data.page.nextCursor))
        throw new Error('unavailable');
      return { ...queue.data, count: count.data.count };
    },
  });
  function finish(result: Result | null, receipt?: Receipt) {
    if (selection?.action === 'publish' && receipt)
      remember({ ...selection.row, status: receipt.status, version: receipt.version });
    if (selection?.action === 'archive' && result) remember(null);
    select(null);
    say(result);
    if (result) {
      page(undefined);
      refresh((n) => n + 1);
    }
    requestAnimationFrame(() => summary.current?.focus());
  }
  function item(row: Row) {
    return (
      <article>
        <Details row={row} lang={lang} />
        <div className="buttons">
          {actions(row).map((action) => (
            <button
              key={action}
              disabled={props.blocked}
              onClick={() => {
                say(null);
                select({ row, action });
              }}
            >
              {t[action]}
            </button>
          ))}
        </div>
      </article>
    );
  }
  return (
    <>
      <p>{t.guide}</p>
      <p role="status" ref={summary} tabIndex={-1}>
        {!online ? t.offline : message && t[message]}
      </p>
      {selection ? (
        <Decision {...props} {...selection} online={online} finish={finish} />
      ) : (
        online && (
          <>
            {list.isFetching ? (
              <p role="status">{workspaceCopy[lang].busy}</p>
            ) : list.isError || !list.data ? (
              <p role="alert">{t.failed}</p>
            ) : (
              <>
                <p>
                  {t.count}: {list.data.count}
                </p>
                {list.data.items.length ? (
                  <ul>
                    {list.data.items.map((row) => (
                      <li key={row.id}>{item(row)}</li>
                    ))}
                  </ul>
                ) : (
                  <p>{t.empty}</p>
                )}
                {recent && (
                  <>
                    <h4>{t.recent}</h4>
                    <p>{t.recentHelp}</p>
                    {item(recent)}
                  </>
                )}
              </>
            )}
            <div className="buttons">
              <button
                disabled={props.blocked || list.isFetching}
                onClick={() => void list.refetch()}
              >
                {t.reload}
              </button>
              {cursor && (
                <button disabled={props.blocked || list.isFetching} onClick={() => page(undefined)}>
                  {t.newest}
                </button>
              )}
              {!list.isFetching && list.isSuccess && list.data.page.hasMore && (
                <button disabled={props.blocked} onClick={() => page(list.data.page.nextCursor!)}>
                  {t.older}
                </button>
              )}
            </div>
          </>
        )
      )}
    </>
  );
}
function Decision({
  row,
  action,
  lang,
  villageName,
  villageId,
  online,
  blocked,
  reauth,
  freshUntil,
  lostScope,
  finish,
}: Props &
  Selection & { online: boolean; finish: (result: Result | null, receipt?: Receipt) => void }) {
  const t = announcementCopy[lang];
  const [reason, change] = useState('');
  const [error, complain] = useState<'independent' | 'refused' | null>(null);
  const [busy, wait] = useState(false);
  const pending = useRef<AbortController | null>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    heading.current?.focus();
    return () => pending.current?.abort();
  }, []);
  const valid =
    action === 'reject'
      ? Object.hasOwn(t.notes, reason)
      : /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(reason);
  async function submit() {
    if (!valid || blocked || pending.current || !navigator.onLine || error === 'independent')
      return;
    if (!actions(row).includes(action)) return finish('conflict');
    if (Date.now() >= freshUntil) return reauth();
    const controller = new AbortController();
    pending.current = controller;
    wait(true);
    complain(null);
    let sent = false;
    try {
      const api = sessionClient(),
        options = await staffPostOptions(api);
      controller.signal.throwIfAborted();
      sent = true;
      const r = await api.POST(`${route}/{id}/${action}`, {
        ...options,
        signal: AbortSignal.any([options.signal, controller.signal]),
        params: { path: { villageId, id: row.id } },
        body: { expectedVersion: row.version, reason },
      });
      if (controller.signal.aborted) return;
      if (
        r.data?.id === row.id &&
        r.data.status === outcomes[action] &&
        Number(r.data.version) === Number(row.version) + 1
      )
        finish('saved', r.data);
      else if (r.response.status === 409) finish('conflict');
      else if (r.response.status === 403 && r.error?.code === 'recent_auth_required') reauth();
      else if (r.response.status === 403 && r.error?.code === 'independent_review_required')
        complain('independent');
      else if ([401, 403, 404].includes(r.response.status)) lostScope(r.response.status);
      else if (r.response.ok || r.response.status >= 500) finish('unknown');
      else complain('refused');
    } catch {
      if (!controller.signal.aborted) {
        if (sent) finish('unknown');
        else complain('refused');
      }
    } finally {
      pending.current = null;
      if (!controller.signal.aborted) wait(false);
    }
  }
  return (
    <>
      <h4 ref={heading} tabIndex={-1}>
        {t[action]}: {villageName}
      </h4>
      <Details row={row} lang={lang} />
      <fieldset disabled={busy || blocked || !online}>
        <legend>{t[action]}</legend>
        <p>{t[`${action}Help`]}</p>
        {action === 'reject' ? (
          <label>
            {t.note}
            <select value={reason} onChange={(e) => change(e.target.value)}>
              <option value="">{t.choose}</option>
              {Object.entries(t.notes).map(([code, label]) => (
                <option key={code} value={code}>
                  {label}
                </option>
              ))}
            </select>
          </label>
        ) : (
          <>
            <label>
              {t.ticket}
              <input
                aria-describedby="announcement-ticket-help"
                autoComplete="off"
                maxLength={64}
                value={reason}
                onChange={(e) => change(e.target.value)}
              />
            </label>
            <p id="announcement-ticket-help">{workspaceCopy[lang].ticket}</p>
          </>
        )}
        <div className="buttons">
          <button onClick={() => finish(null)}>{t.cancel}</button>
          <button disabled={!valid || error === 'independent'} onClick={() => void submit()}>
            {t.confirm}
          </button>
        </div>
      </fieldset>
      {busy && <p role="status">{t.busy}</p>}
      {error && <p role="alert">{t[error]}</p>}
    </>
  );
}
