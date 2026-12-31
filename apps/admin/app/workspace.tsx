'use client';
import { useQuery } from '@tanstack/react-query';
import { useRef, useState, type FormEvent } from 'react';
import type { components } from '@villora/api-client';
import { sessionClient, staffPostOptions } from './session';
import { AuditPanel } from './audit';
import { AnnouncementQueue } from './announcement-queue';
import { ReportQueue } from './report-queue';
import { Contacts } from './contacts';
import { workspaceCopy } from './workspace-copy';

type Props = {
  actor: string;
  lang: keyof typeof workspaceCopy;
  freshUntil: number;
  blocked: boolean;
  reauth: () => void;
  checkSession: () => void;
};
type Snapshot = { view: components['schemas']['DescriptionView']; tag: string };
const route = '/api/v1/admin/workspace/villages/{villageId}/description';
const readOptions = { retry: false, gcTime: 0, networkMode: 'always' } as const;
const timeout = (signal: AbortSignal) => AbortSignal.any([signal, AbortSignal.timeout(15000)]);

export function Workspace(props: Props) {
  const t = workspaceCopy[props.lang];
  const [choice, choose] = useState('');
  const [denied, setDenied] = useState(false);
  const villages = useQuery({
    ...readOptions,
    queryKey: ['workspace', props.actor, 'villages'],
    queryFn: async ({ signal }) => {
      const r = await sessionClient().GET('/api/v1/admin/workspace/villages', {
        signal: timeout(signal),
      });
      if (r.response.status === 401) props.checkSession();
      if (!r.data) throw new Error('unavailable');
      return r.data;
    },
  });
  const village = !villages.isError && villages.data?.find((v) => v.villageId === choice);
  function lostScope(status: number) {
    choose('');
    setDenied(true);
    if (status === 403 || status === 404) void villages.refetch();
    props.checkSession();
  }
  return (
    <section aria-labelledby="workspace">
      <h2 id="workspace">{t.title}</h2>
      {denied && <p role="alert">{t.denied}</p>}
      <fieldset disabled={props.blocked}>
        <legend>{t.choose}</legend>
        {villages.isPending ? (
          <p role="status">{t.busy}</p>
        ) : villages.isError ? (
          <>
            <p role="alert">{t.failed}</p>
            <button onClick={() => void villages.refetch()}>{t.reload}</button>
          </>
        ) : villages.data.length === 0 ? (
          <p>{t.empty}</p>
        ) : (
          <select
            aria-label={t.choose}
            value={village ? choice : ''}
            onChange={(e) => {
              choose(e.target.value);
              setDenied(false);
            }}
          >
            <option value="">{t.choose}</option>
            {villages.data.map((v) => (
              <option value={v.villageId} key={v.villageId}>
                {(props.lang === 'te' && v.nameLocal) || v.nameEn}
              </option>
            ))}
          </select>
        )}
      </fieldset>
      {village && (
        <>
          <AnnouncementQueue
            key={`announcements:${choice}`}
            {...props}
            villageId={choice}
            villageName={(props.lang === 'te' && village.nameLocal) || village.nameEn}
            lostScope={lostScope}
          />
          <ReportQueue
            key={`reports:${choice}`}
            {...props}
            villageId={choice}
            villageName={(props.lang === 'te' && village.nameLocal) || village.nameEn}
            lostScope={lostScope}
          />
          <Description
            key={`description:${choice}`}
            {...props}
            villageId={choice}
            lostScope={lostScope}
          />
          <AuditPanel key={`audit:${choice}`} {...props} villageId={choice} lostScope={lostScope} />
          <Contacts
            key={`contacts:${choice}`}
            {...props}
            villageId={choice}
            villageName={(props.lang === 'te' && village.nameLocal) || village.nameEn}
            lostScope={lostScope}
          />
        </>
      )}
    </section>
  );
}
export type DetailProps = Props & { villageId: string; lostScope: (status: number) => void };
function Description(props: DetailProps) {
  const t = workspaceCopy[props.lang];
  const { villageId } = props;
  const read = useQuery({
    ...readOptions,
    staleTime: Infinity,
    queryKey: ['workspace', props.actor, villageId, 'description'],
    queryFn: async ({ signal }): Promise<Snapshot> => {
      const r = await sessionClient().GET(route, {
        params: { path: { villageId } },
        signal: timeout(signal),
      });
      if ([401, 404].includes(r.response.status)) props.lostScope(r.response.status);
      const tag = r.response.headers.get('ETag');
      if (r.data?.villageId !== villageId || !tag) throw new Error('unavailable');
      return { view: r.data, tag };
    },
  });
  const [reloadCount, nextLoad] = useState(0);
  const [versions, record] = useState<(number | string)[]>([]);
  return (
    <>
      <h3>{t.description}</h3>
      {read.isFetching ? (
        <p role="status">{t.busy}</p>
      ) : read.isError || !read.data ? (
        <>
          <p role="alert">{t.failed}</p>
          <button disabled={props.blocked} onClick={() => void read.refetch()}>
            {t.reload}
          </button>
        </>
      ) : (
        <Editor
          {...props}
          key={reloadCount}
          initial={read.data}
          reload={() => {
            nextLoad((n) => n + 1);
            void read.refetch();
          }}
          record={(v) => record((prev) => [v, ...prev].slice(0, 20))}
        />
      )}
      <h3>{t.history}</h3>
      <p>{t.historyHelp}</p>
      <ol>
        {versions.map((v) => (
          <li key={v}>
            {t.version} {v}
          </li>
        ))}
      </ol>
    </>
  );
}
function Editor({
  initial,
  reload,
  record,
  villageId,
  lang,
  freshUntil,
  reauth,
  blocked,
  lostScope,
}: DetailProps & {
  initial: Snapshot;
  reload: () => void;
  record: (version: number | string) => void;
}) {
  const t = workspaceCopy[lang];
  const [snapshot, update] = useState(initial);
  const [text, edit] = useState(initial.view.description);
  const [reason, ticket] = useState('');
  const [message, say] = useState<'saved' | 'stale' | 'failed' | 'unknown' | null>(null);
  const [busy, setBusy] = useState(false);
  const pending = useRef(false);
  const locked = message === 'stale' || message === 'unknown';
  const valid =
    /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(reason) &&
    !Array.from(text).some((c) => {
      const n = c.charCodeAt(0);
      return n < 32 || (n >= 127 && n <= 159);
    });
  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!valid || blocked || locked || pending.current || text === snapshot.view.description)
      return;
    if (Date.now() >= freshUntil) {
      reauth();
      return;
    }
    pending.current = true;
    setBusy(true);
    say(null);
    try {
      const api = sessionClient();
      const r = await api.PUT(route, {
        ...(await staffPostOptions(api)),
        params: { path: { villageId }, header: { 'If-Match': snapshot.tag } },
        body: { description: text, reason },
      });
      const tag = r.response.headers.get('ETag');
      if (r.data?.villageId === villageId && tag) {
        update({ view: r.data, tag });
        edit(r.data.description);
        ticket('');
        record(r.data.version);
        say('saved');
      } else if ([401, 404].includes(r.response.status)) lostScope(r.response.status);
      else if ([412, 428].includes(r.response.status)) say('stale');
      else if (r.response.status === 403 && r.error?.code === 'recent_auth_required') reauth();
      else say(r.response.ok || r.response.status >= 500 ? 'unknown' : 'failed');
    } catch {
      say('unknown');
    } finally {
      pending.current = false;
      setBusy(false);
    }
  }
  return (
    <form onSubmit={submit}>
      <fieldset disabled={blocked || busy}>
        <legend>
          {t.version} {snapshot.view.version}
        </legend>
        <label htmlFor="public-description">{t.description}</label>
        <textarea
          id="public-description"
          value={text}
          onChange={(e) => edit(e.target.value)}
          maxLength={2000}
          aria-describedby="description-help"
          readOnly={locked}
        />
        <p id="description-help">{t.help}</p>
        <label>
          {t.reason}
          <input
            value={reason}
            onChange={(e) => ticket(e.target.value)}
            maxLength={64}
            required
            readOnly={locked}
            aria-describedby="ticket-help"
          />
        </label>
        <p id="ticket-help">{t.ticket}</p>
        <button disabled={!valid || locked || text === snapshot.view.description}>{t.save}</button>
        {message && <p role="status">{t[message]}</p>}
        {busy && <p role="status">{t.busy}</p>}
        {locked && (
          <button type="button" onClick={reload}>
            {t.reload}
          </button>
        )}
      </fieldset>
    </form>
  );
}
