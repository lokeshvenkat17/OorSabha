'use client';
import { useQuery } from '@tanstack/react-query';
import type { components } from '@villora/api-client';
import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { reportCopy } from './report-copy';
import { workspaceCopy } from './workspace-copy';
import { sessionClient, staffPostOptions } from './session';
import type { DetailProps } from './workspace';

const route = '/api/v1/admin/workspace/villages/{villageId}/reports';
type Report = components['schemas']['ReportItem'];
type Props = DetailProps & { villageName: string };
function subscribeOnline(notify: () => void) {
  window.addEventListener('online', notify);
  window.addEventListener('offline', notify);
  return () => {
    window.removeEventListener('online', notify);
    window.removeEventListener('offline', notify);
  };
}
function Facts({ row, lang }: { row: Report; lang: Props['lang'] }) {
  const t = reportCopy[lang];
  const category = Object.hasOwn(t.categories, row.category)
    ? t.categories[row.category as keyof typeof t.categories]
    : t.categories.other;
  // Render resident text as text only and mask phone-like digit sequences, including local digits.
  const body = row.body.replace(/(?:\+?\p{Nd}[\s().-]*){6,}\p{Nd}/gu, '••••');
  return (
    <>
      <strong>
        {row.parentId ? t.comment : t.post} · {category}
      </strong>
      {' · '}
      <time dateTime={row.createdAt}>
        {new Date(row.createdAt).toLocaleString(lang === 'te' ? 'te-IN' : 'en-IN', {
          timeZone: 'Asia/Kolkata',
        })}{' '}
        IST
      </time>
      {row.hidden && <p>{t.hidden}</p>}
      <p dir="auto" className="report-body">
        {body || t.noText}
      </p>
    </>
  );
}
export function ReportQueue(props: Props) {
  const t = reportCopy[props.lang];
  const [open, toggle] = useState(false);
  return (
    <section aria-labelledby="reports-title">
      <h3 id="reports-title">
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
  const { actor, villageId, lang, blocked, lostScope } = props;
  const t = reportCopy[lang];
  const online = useSyncExternalStore(
    subscribeOnline,
    () => navigator.onLine,
    () => true,
  );
  const [cursor, page] = useState<string>();
  const [selection, review] = useState<Report | null>(null);
  const [notice, say] = useState<'done' | 'stale' | null>(null);
  const listHeading = useRef<HTMLParagraphElement>(null);
  const list = useQuery({
    queryKey: ['workspace', actor, villageId, 'open-reports', cursor ?? null],
    retry: false,
    gcTime: 0,
    networkMode: 'always',
    enabled: online && !selection,
    queryFn: async ({ signal }) => {
      const r = await sessionClient().GET(route, {
        params: { path: { villageId }, query: { limit: 10, cursor } },
        signal: AbortSignal.any([signal, AbortSignal.timeout(15000)]),
      });
      if (!signal.aborted && [401, 403, 404].includes(r.response.status))
        lostScope(r.response.status);
      if (!r.data || (r.data.page.hasMore && !r.data.page.nextCursor))
        throw new Error('unavailable');
      return r.data;
    },
  });
  function close(result: typeof notice) {
    say(result);
    review(null);
    if (result) page(undefined);
    requestAnimationFrame(() => listHeading.current?.focus());
  }
  return (
    <>
      <p role="status" ref={listHeading} tabIndex={-1}>
        {!online ? t.offline : !selection && list.isFetching ? t.loading : notice && t[notice]}
      </p>
      {selection ? (
        <Resolution {...props} row={selection} online={online} close={close} />
      ) : (
        online &&
        !list.isFetching && (
          <>
            {list.isError || !list.data ? (
              <p role="alert">{t.failed}</p>
            ) : list.data.items.length === 0 ? (
              <p role="status">{t.empty}</p>
            ) : (
              <ol>
                {list.data.items.map((row) => (
                  <li key={row.id}>
                    <Facts row={row} lang={lang} />
                    <button
                      disabled={blocked}
                      onClick={() => {
                        say(null);
                        review(row);
                      }}
                    >
                      {t.review}
                    </button>
                  </li>
                ))}
              </ol>
            )}
            <div className="buttons">
              <button
                disabled={blocked}
                onClick={() => {
                  say(null);
                  void list.refetch();
                }}
              >
                {t.reload}
              </button>
              {cursor && (
                <button
                  disabled={blocked}
                  onClick={() => {
                    say(null);
                    page(undefined);
                  }}
                >
                  {t.first}
                </button>
              )}
              {list.isSuccess && list.data.page.hasMore && (
                <button
                  disabled={blocked}
                  onClick={() => {
                    say(null);
                    page(list.data.page.nextCursor!);
                  }}
                >
                  {t.next}
                </button>
              )}
            </div>
          </>
        )
      )}
    </>
  );
}
function Resolution({
  villageId,
  villageName,
  lang,
  blocked,
  freshUntil,
  reauth,
  lostScope,
  row,
  online,
  close,
}: Props & {
  row: Report;
  online: boolean;
  close: (result: 'done' | 'stale' | null) => void;
}) {
  const t = reportCopy[lang];
  const [decision, decide] = useState<'' | 'remove' | 'dismiss'>('');
  const [reason, ticket] = useState('');
  const [feedback, say] = useState<'unknown' | 'refused' | null>(null);
  const [busy, setBusy] = useState(false);
  const pending = useRef<AbortController | null>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    heading.current?.focus();
    return () => pending.current?.abort();
  }, []);
  const valid = !!decision && /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(reason);
  async function confirm() {
    if (!valid || pending.current || blocked || !navigator.onLine) return;
    if (Date.now() >= freshUntil) {
      reauth();
      return;
    }
    const controller = new AbortController();
    pending.current = controller;
    setBusy(true);
    try {
      const api = sessionClient(),
        options = await staffPostOptions(api);
      controller.signal.throwIfAborted();
      const r = await api.POST(`${route}/{reportId}/resolution`, {
        ...options,
        signal: AbortSignal.any([controller.signal, options.signal]),
        params: { path: { villageId, reportId: row.id } },
        body: { decision, reason },
      });
      if (controller.signal.aborted) return;
      if (r.response.status === 204) close('done');
      else if (r.response.status === 409) close('stale');
      else if (r.response.status === 403 && r.error?.code === 'recent_auth_required') reauth();
      else if ([401, 403, 404].includes(r.response.status)) lostScope(r.response.status);
      else say(r.response.ok || r.response.status >= 500 ? 'unknown' : 'refused');
    } catch {
      if (!controller.signal.aborted) say('unknown');
    } finally {
      pending.current = null;
      if (!controller.signal.aborted) setBusy(false);
    }
  }
  // After an ambiguous response only the original (report, decision, ticket) is safe to replay.
  return (
    <>
      <h4 tabIndex={-1} ref={heading}>
        {t.review}: {villageName}
      </h4>
      <Facts row={row} lang={lang} />
      <fieldset disabled={blocked || busy || !online}>
        <legend>{t.decision}</legend>
        <label>
          {t.decision}
          <select
            disabled={feedback === 'unknown'}
            value={decision}
            onChange={(e) => {
              const d = e.target.value;
              decide(d === 'remove' || d === 'dismiss' ? d : '');
            }}
          >
            <option value="">{t.choose}</option>
            <option value="dismiss">{t.dismiss}</option>
            <option value="remove">{t.remove}</option>
          </select>
        </label>
        {decision && (
          <p>
            {decision === 'dismiss' ? t.dismissHelp : row.parentId ? t.removeComment : t.removePost}
          </p>
        )}
        <label>
          {t.reason}
          <input
            value={reason}
            maxLength={64}
            readOnly={feedback === 'unknown'}
            aria-describedby="report-ticket-help"
            autoComplete="off"
            onChange={(e) => ticket(e.target.value)}
          />
        </label>
        <p id="report-ticket-help">{workspaceCopy[lang].ticket}</p>
        <div className="buttons">
          <button onClick={() => close(null)}>{t.cancel}</button>
          <button disabled={!valid} onClick={() => void confirm()}>
            {feedback === 'unknown' ? t.retry : t.confirm}
          </button>
        </div>
      </fieldset>
      <p role="status">{busy ? t.saving : feedback && t[feedback]}</p>
    </>
  );
}
