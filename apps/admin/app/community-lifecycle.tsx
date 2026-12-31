'use client';
import { useQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { lifecycleCopy } from './lifecycle-copy';
import { managementCopy } from './management-copy';
import { sessionClient, staffPostOptions } from './session';

export type PlatformPanelProps = {
  actor: string;
  lang: keyof typeof lifecycleCopy;
  blocked: boolean;
  freshUntil: number;
  reauth: () => void;
  checkSession: () => void;
};
type State = keyof typeof lifecycleCopy.en.states;
const transitions: Record<State, State[]> = {
  draft: ['active-unpublished'],
  suspended: ['active-unpublished'],
  'active-public': ['active-unpublished', 'suspended'],
  'active-unpublished': ['active-public', 'draft', 'suspended'],
};
const list = '/api/v1/admin/communities';
const detail = `${list}/{villageId}`;
const reads = { retry: false, gcTime: 0, staleTime: Infinity, networkMode: 'always' } as const;
function known(state: string): state is State {
  return Object.hasOwn(transitions, state);
}
function timeout(signal: AbortSignal) {
  return AbortSignal.any([signal, AbortSignal.timeout(15000)]);
}

export function CommunityLifecycle({
  actor,
  lang,
  blocked,
  freshUntil,
  reauth,
  checkSession,
}: PlatformPanelProps) {
  const t = lifecycleCopy[lang],
    m = managementCopy[lang];
  const [open, setOpen] = useState(false),
    [villageId, choose] = useState('');
  const [revision, reload] = useState(0),
    [target, setTarget] = useState<State | ''>('');
  const [reason, setReason] = useState(''),
    [review, setReview] = useState(false);
  const [busy, setBusy] = useState(false),
    lock = useRef(false);
  const [message, say] = useState<'done' | 'fresh' | 'stale' | 'unknown' | 'refused' | null>(null);
  const summary = useRef<HTMLHeadingElement>(null),
    reviewButton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (review) summary.current?.focus();
  }, [review]);
  function check(status: number) {
    if (status === 401 || status === 403) checkSession();
  }
  const places = useQuery({
    ...reads,
    enabled: open,
    queryKey: ['community-options', actor, revision],
    queryFn: async ({ signal }) => {
      const r = await sessionClient().GET(list, { signal: timeout(signal) });
      check(r.response.status);
      if (!r.data) throw new Error(String(r.response.status));
      return r.data;
    },
  });
  const selected = places.data?.find((v) => v.villageId === villageId);
  const snapshot = useQuery({
    ...reads,
    enabled: !!selected && places.isSuccess,
    queryKey: ['community-state', actor, villageId, revision],
    queryFn: async ({ signal }) => {
      const r = await sessionClient().GET(detail, {
        params: { path: { villageId } },
        signal: timeout(signal),
      });
      check(r.response.status);
      const etag = r.response.headers.get('etag');
      if (!etag || !r.data || r.data.villageId !== villageId || !known(r.data.state))
        throw new Error(String(r.response.status));
      return { view: r.data, state: r.data.state, etag };
    },
  });
  const current = selected && snapshot.isSuccess ? snapshot.data : undefined;
  const valid =
    current &&
    target &&
    transitions[current.state].includes(target) &&
    /^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$/.test(reason);
  function reset() {
    setReview(false);
    setTarget('');
    setReason('');
  }
  function fresh() {
    if (Date.now() < freshUntil) return true;
    setReview(false);
    say('fresh');
    reauth();
    return false;
  }
  async function confirm() {
    if (!review || !valid || !current || blocked || lock.current || !fresh()) return;
    lock.current = true;
    setBusy(true);
    say(null);
    try {
      const api = sessionClient(),
        options = await staffPostOptions(api);
      const r = await api.PUT(detail, {
        ...options,
        params: { path: { villageId }, header: { 'If-Match': current.etag } },
        body: { state: target, reason },
      });
      if (r.response.ok && r.data?.villageId === villageId && r.data.state === target) {
        reset();
        say('done');
      } else if (r.response.status === 403 && r.error?.code === 'recent_auth_required') {
        say('fresh');
        reauth();
      } else if ([404, 409, 412, 428].includes(r.response.status)) {
        setTarget('');
        say('stale');
      } else {
        check(r.response.status);
        say(r.response.status >= 500 || r.response.ok ? 'unknown' : 'refused');
      }
    } catch {
      say('unknown');
    } finally {
      setReview(false);
      reload((n) => n + 1);
      setBusy(false);
      lock.current = false;
    }
  }
  const error = places.error || (selected && snapshot.error);
  return (
    <section aria-labelledby="community-lifecycle">
      <h2 id="community-lifecycle">{t.title}</h2>
      <p>{t.browse}</p>
      <fieldset disabled={blocked || busy}>
        <button
          disabled={places.isFetching || (!!selected && snapshot.isFetching)}
          onClick={() => {
            setOpen(true);
            reload((n) => n + 1);
            reset();
            say(null);
          }}
        >
          {open ? t.refresh : t.open}
        </button>
        {places.isSuccess &&
          (places.data.length ? (
            <label>
              {t.select}
              <select
                value={selected ? villageId : ''}
                onChange={(e) => {
                  choose(e.target.value);
                  reset();
                  say(null);
                }}
              >
                <option value="">{t.select}</option>
                {places.data.map((v) => (
                  <option key={v.villageId} value={v.villageId}>
                    {v.nameEn} (LGD {v.lgdCode})
                  </option>
                ))}
              </select>
            </label>
          ) : (
            <p>{t.empty}</p>
          ))}
        <p role="status">
          {busy || places.isFetching || (selected && snapshot.isFetching)
            ? m.busy
            : error
              ? ['401', '403'].includes(error.message)
                ? m.refused
                : m.unavailable
              : ''}
        </p>
        {current && (
          <>
            <h3>
              {current.view.nameEn} (LGD {current.view.lgdCode})
            </h3>
            <p>
              {t.current}: <strong>{t.states[current.state]}</strong>
            </p>
            <p>
              {t.community}: {current.state === 'active-public' ? t.allowed : t.denied}
            </p>
            <fieldset hidden={review}>
              <legend>{t.target}</legend>
              <label>
                {t.target}
                <select
                  value={target}
                  onChange={(e) => {
                    const v = e.target.value;
                    setTarget(known(v) ? v : '');
                    say(null);
                  }}
                >
                  <option value="">{t.choose}</option>
                  {transitions[current.state].map((s) => (
                    <option key={s} value={s}>
                      {t.states[s]}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                {m.reason}
                <input
                  maxLength={64}
                  value={reason}
                  aria-describedby="community-ticket"
                  onChange={(e) => setReason(e.target.value)}
                />
              </label>
              <p id="community-ticket">{m.ticket}</p>
              <button
                ref={reviewButton}
                disabled={!valid}
                onClick={() => {
                  if (fresh()) {
                    say(null);
                    setReview(true);
                  }
                }}
              >
                {t.review}
              </button>
            </fieldset>
            {review && target && (
              <div>
                <h4 tabIndex={-1} ref={summary}>
                  {t.review}: {current.view.nameEn} (LGD {current.view.lgdCode})
                </h4>
                <p>
                  {t.current}: {t.states[current.state]}
                  <br />
                  {t.target}: {t.states[target]}
                </p>
                <p>{t.browse}</p>
                <p>
                  {t.community}: {target === 'active-public' ? t.allowed : t.denied}
                </p>
                <p>{t.retain}</p>
                <p>
                  {m.reason}: {reason}
                </p>
                <div className="buttons">
                  <button
                    onClick={() => {
                      setReview(false);
                      requestAnimationFrame(() => reviewButton.current?.focus());
                    }}
                  >
                    {t.cancel}
                  </button>
                  <button onClick={() => void confirm()}>{t.confirm}</button>
                </div>
              </div>
            )}
          </>
        )}
      </fieldset>
      <p role="status">{message && (message === 'refused' ? m.refused : t[message])}</p>
    </section>
  );
}
