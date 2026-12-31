'use client';
import { useQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import type { components } from '@villora/api-client';
import { managementCopy } from './management-copy';
import { sessionClient, staffPostOptions } from './session';

type Schema = components['schemas'];
type Village = Schema['VillageSummary'];
type Person = Schema['VillageAdminUser'];
type Lang = keyof typeof managementCopy;
type Props = {
  saved: SavedAttempt | null;
  remember: (v: { village: Village; attempt: Attempt } | null) => void;
  lang: Lang;
  freshUntil: number;
  blocked: boolean;
  reauth: () => void;
  checkSession: () => void;
};
type Attempt = { key: string; etag: string; body: Schema['ChangeRequest'] };
export type SavedAttempt = { actor: string; village: Village; attempt: Attempt };
const base = '/api/v1/admin/villages/{villageId}/admins';
const reads = {
  retry: false,
  staleTime: Infinity,
  gcTime: 0,
  networkMode: 'always',
  refetchOnWindowFocus: false,
} as const;
function timeout(signal: AbortSignal) {
  return AbortSignal.any([signal, AbortSignal.timeout(15000)]);
}
function villageName(v: Village) {
  return `${v.displayName} · ${v.subdistrict.displayName} · ${v.district.displayName} (${v.officialCode})`;
}
function personName(p: Person) {
  return `${p.displayName} (${p.userId})`;
}
function Search({
  label,
  lang,
  max,
  onSearch,
  onEdit,
}: {
  label: string;
  lang: Lang;
  max: number;
  onSearch: (s: string) => void;
  onEdit: () => void;
}) {
  const [value, setValue] = useState('');
  return (
    <form
      onSubmit={(e) => {
        e.preventDefault();
        if (value.trim().length >= 2) onSearch(value.trim());
      }}
    >
      <label>
        {label}
        <input
          type="search"
          minLength={2}
          maxLength={max}
          value={value}
          onChange={(e) => {
            setValue(e.target.value);
            onEdit();
          }}
          required
        />
      </label>
      <button disabled={value.trim().length < 2}>{managementCopy[lang].search}</button>
    </form>
  );
}
export function Assignments(props: Props) {
  const { lang, blocked } = props;
  const t = managementCopy[lang];
  const [village, choose] = useState<Village | null>(props.saved?.village ?? null);
  const [prefix, search] = useState('');
  const places = useQuery({
    ...reads,
    queryKey: ['published-villages', prefix, lang],
    enabled: !!prefix && !village,
    queryFn: async ({ signal }) => {
      const r = await sessionClient().GET('/api/v1/villages/search', {
        params: { query: { q: prefix, limit: 20 } },
        headers: { 'Accept-Language': lang },
        signal: timeout(signal),
      });
      if (!r.data) throw new Error();
      return r.data.items;
    },
  });
  return (
    <section aria-labelledby="management">
      <h2 id="management">{t.title}</h2>
      <p>{t.scope}</p>
      <fieldset disabled={blocked}>
        {village ? (
          <VillagePanel
            key={village.id}
            {...props}
            village={village}
            leave={() => {
              choose(null);
              search('');
            }}
          />
        ) : (
          <>
            <Search
              label={t.village}
              lang={lang}
              max={80}
              onSearch={(s) => {
                if (prefix === s) void places.refetch();
                else search(s);
              }}
              onEdit={() => search('')}
            />
            {prefix && (
              <div aria-live="polite">
                {places.isFetching ? (
                  t.busy
                ) : places.isError ? (
                  t.unavailable
                ) : (
                  <>
                    <p>{places.data?.length ? t.limit : t.empty}</p>
                    <ul>
                      {places.data?.map((v) => (
                        <li key={v.id}>
                          <button onClick={() => choose(v)}>
                            {t.choose}: {villageName(v)}
                          </button>
                        </li>
                      ))}
                    </ul>
                  </>
                )}
              </div>
            )}
          </>
        )}
      </fieldset>
    </section>
  );
}
function VillagePanel({
  village,
  leave,
  lang,
  freshUntil,
  reauth,
  checkSession,
  saved,
  remember,
}: Props & { village: Village; leave: () => void }) {
  const t = managementCopy[lang];
  const path = { villageId: village.id };
  const [rev, refresh] = useState(0);
  const [cursor, page] = useState<string>();
  const [histCursor, histPage] = useState<string>();
  const [prefix, search] = useState('');
  const [action, setAction] = useState<'grant' | 'replace' | 'revoke'>('grant');
  const [added, add] = useState('');
  const [removed, remove] = useState('');
  const [reason, setReason] = useState('');
  const [attempt, setAttempt] = useState<Attempt | null>(saved?.attempt ?? null);
  const [working, setWorking] = useState(false);
  const lock = useRef(false);
  const [message, say] = useState<'unknown' | 'stale' | 'done' | 'fresh' | 'refused' | null>(null);
  function check<T>(r: { response: Response; data?: T }) {
    if (r.response.status === 401) checkSession();
    if (!r.data) throw new Error(String(r.response.status));
    return r.data;
  }
  const roster = useQuery({
    ...reads,
    queryKey: ['roster', village.id, rev, cursor],
    queryFn: async ({ signal }) => {
      const r = await sessionClient().GET(base, {
        params: { path, query: { cursor, limit: 20 } },
        signal: timeout(signal),
      });
      const data = check(r);
      const etag = r.response.headers.get('etag');
      if (!etag) throw new Error();
      return { data, etag };
    },
  });
  const history = useQuery({
    ...reads,
    queryKey: ['history', village.id, rev, histCursor],
    enabled: roster.isSuccess,
    queryFn: async ({ signal }) =>
      check(
        await sessionClient().GET(`${base}/history`, {
          params: { path, query: { cursor: histCursor, limit: 20 } },
          signal: timeout(signal),
        }),
      ),
  });
  const eligible = useQuery({
    ...reads,
    queryKey: ['eligible', village.id, rev, prefix],
    enabled: !!prefix && action !== 'revoke' && roster.isSuccess,
    queryFn: async ({ signal }) =>
      check(
        await sessionClient().GET(`${base}/eligible`, {
          params: { path, query: { q: prefix } },
          signal: timeout(signal),
        }),
      ),
  });
  function reset() {
    page(undefined);
    histPage(undefined);
    refresh((n) => n + 1);
    setAttempt(null);
    remember(null);
    add('');
    remove('');
    search('');
    setReason('');
  }
  const incoming = action === 'revoke' ? null : eligible.data?.find((u) => u.userId === added);
  const outgoing =
    action === 'grant' ? null : roster.data?.data.items.find((u) => u.userId === removed);
  const ready =
    incoming !== undefined &&
    outgoing !== undefined &&
    !!roster.data &&
    /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(reason);
  async function submit() {
    if (lock.current || (!attempt && !ready)) return;
    const a = attempt ?? {
      key: crypto.randomUUID(),
      etag: roster.data!.etag,
      body: { added: incoming?.userId ?? null, removed: outgoing?.userId ?? null, reason },
    };
    setAttempt(a);
    remember({ village, attempt: a });
    if (Date.now() >= freshUntil) {
      say('fresh');
      reauth();
      return;
    }
    lock.current = true;
    setWorking(true);
    say(null);
    try {
      const api = sessionClient();
      const options = await staffPostOptions(api);
      const r = await api.POST(`${base}/changes`, {
        ...options,
        params: { path, header: { 'If-Match': a.etag, 'Idempotency-Key': a.key } },
        body: a.body,
      });
      if (r.response.status === 200 && r.data) {
        reset();
        say('done');
      } else if (r.response.status === 401) {
        say('fresh');
        reauth();
        checkSession();
      } else if (r.response.status === 403 && r.error?.code === 'recent_auth_required') {
        say('fresh');
        reauth();
      } else if ([404, 409, 412, 428].includes(r.response.status)) {
        reset();
        say('stale');
      } else say(r.response.status >= 500 ? 'unknown' : 'refused');
    } catch {
      say('unknown');
    } finally {
      lock.current = false;
      setWorking(false);
    }
  }
  const receipt = (h: Schema['AssignmentChange']) => (
    <li key={h.version}>
      <strong>
        {h.added ? (h.removed ? t.replace : t.grant) : t.revoke} · {h.reason}
      </strong>
      <br />
      {t.actor}: {h.actor} ·{' '}
      <time dateTime={h.at}>
        {new Date(h.at).toLocaleString(lang === 'te' ? 'te-IN' : 'en-IN')}
      </time>
      <br />
      {h.removed && (
        <>
          {t.outgoing}: {h.removed}
          <br />
        </>
      )}
      {h.added && (
        <>
          {t.incoming}: {h.added}
          <br />
        </>
      )}
      {t.version}: {h.version} · {t.ref}: {h.correlationId}
    </li>
  );
  const next = roster.data?.data.page.nextCursor;
  const older = history.data?.page.nextCursor;
  return (
    <>
      <h3>{villageName(village)}</h3>
      <div className="buttons">
        <button disabled={!!attempt} onClick={leave}>
          {t.other}
        </button>
        <button
          disabled={!!attempt}
          onClick={() => {
            reset();
            say(null);
          }}
        >
          {t.refresh}
        </button>
      </div>
      <h3>{t.current}</h3>
      <div aria-live="polite">
        {roster.isPending ? (
          t.busy
        ) : roster.isError ? (
          roster.error.message === '404' ? (
            t.inactive
          ) : (
            t.unavailable
          )
        ) : roster.data.data.items.length ? (
          <ul>
            {roster.data.data.items.map((p) => (
              <li key={p.userId}>{personName(p)}</li>
            ))}
          </ul>
        ) : (
          t.empty
        )}
      </div>
      {next && (
        <button
          disabled={!!attempt}
          onClick={() => {
            page(next);
            remove('');
          }}
        >
          {t.next}: {t.current}
        </button>
      )}
      {roster.isSuccess && (
        <>
          <fieldset disabled={!!attempt}>
            <legend>{t.change}</legend>
            <label>
              {t.action}
              <select
                value={action}
                onChange={(e) => {
                  setAction(e.target.value as typeof action);
                  remove('');
                  add('');
                  search('');
                  say(null);
                }}
              >
                {(['grant', 'replace', 'revoke'] as const).map((k) => (
                  <option value={k} key={k}>
                    {t[k]}
                  </option>
                ))}
              </select>
            </label>
            {action !== 'grant' && (
              <label>
                {t.outgoing}
                <select value={removed} onChange={(e) => remove(e.target.value)}>
                  <option value="">{t.select}</option>
                  {roster.data.data.items.map((u) => (
                    <option key={u.userId} value={u.userId}>
                      {personName(u)}
                    </option>
                  ))}
                </select>
              </label>
            )}
            {action !== 'revoke' && (
              <>
                <Search
                  key={rev}
                  label={t.eligible}
                  max={64}
                  lang={lang}
                  onEdit={() => {
                    search('');
                    add('');
                  }}
                  onSearch={(s) => {
                    add('');
                    if (s === prefix) void eligible.refetch();
                    else search(s);
                  }}
                />
                {prefix && (
                  <p role="status">
                    {eligible.isFetching
                      ? t.busy
                      : eligible.isError
                        ? t.unavailable
                        : eligible.data?.length
                          ? t.limit
                          : t.empty}
                  </p>
                )}
                <label>
                  {t.incoming}
                  <select value={added} onChange={(e) => add(e.target.value)}>
                    <option value="">{t.select}</option>
                    {eligible.data?.map((u) => (
                      <option key={u.userId} value={u.userId}>
                        {personName(u)}
                      </option>
                    ))}
                  </select>
                </label>
              </>
            )}
            <label>
              {t.reason}
              <input
                maxLength={64}
                value={reason}
                aria-describedby="ticket-help"
                onChange={(e) => setReason(e.target.value)}
              />
            </label>
            <p id="ticket-help">{t.ticket}</p>
            <button disabled={!ready} onClick={() => void submit()}>
              {t.submit}
            </button>
          </fieldset>
        </>
      )}
      {attempt && (
        <div>
          <h3>{t.pending}</h3>
          <p>
            {attempt.body.added ? (attempt.body.removed ? t.replace : t.grant) : t.revoke} ·{' '}
            {attempt.body.reason}
          </p>
          {attempt.body.removed && (
            <p>
              {t.outgoing}: {outgoing ? personName(outgoing) : attempt.body.removed}
            </p>
          )}
          {attempt.body.added && (
            <p>
              {t.incoming}: {incoming ? personName(incoming) : attempt.body.added}
            </p>
          )}
          <div className="buttons">
            <button disabled={working} onClick={() => void submit()}>
              {t.retry}
            </button>
            <button
              disabled={working}
              onClick={() => {
                reset();
                say(null);
              }}
            >
              {t.discard}
            </button>
          </div>
        </div>
      )}
      <p role="status">{working ? t.busy : message ? t[message] : ''}</p>
      {roster.isSuccess && (
        <>
          <h3>{t.history}</h3>
          <div aria-live="polite">
            {history.isPending ? (
              t.busy
            ) : history.isError ? (
              t.unavailable
            ) : history.data.items.length ? (
              <ol>{history.data.items.map(receipt)}</ol>
            ) : (
              t.empty
            )}
          </div>
          {older && (
            <button onClick={() => histPage(older)}>
              {t.next}: {t.history}
            </button>
          )}
        </>
      )}
    </>
  );
}
