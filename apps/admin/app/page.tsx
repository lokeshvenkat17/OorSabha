'use client';
import { QueryClient, QueryClientProvider, useQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { copy } from './copy';
import { Assignments, type SavedAttempt } from './assignments';
import { managementCopy } from './management-copy';
import { checkAccess, sessionClient, staffPostOptions } from './session';

import { CommunityLifecycle } from './community-lifecycle';
import { PlatformAudit } from './platform-audit';
import { Workspace } from './workspace';
function Portal() {
  const [lang, setLang] = useState<keyof typeof copy>('en');
  const t = copy[lang];
  useEffect(() => {
    document.documentElement.lang = lang;
    document.title = t.title;
  }, [lang, t]);
  const [mode, setMode] = useState<'platform' | 'village'>('platform');
  const [challenge, setChallenge] = useState(false);
  const [busy, setBusy] = useState(false);
  const [notice, setNotice] = useState<'refused' | 'unavailable' | null>(null);
  const [freshUntil, setFreshUntil] = useState(0);
  const [saved, save] = useState<SavedAttempt | null>(null);
  const pending = useRef(false);
  const heading = useRef<HTMLHeadingElement>(null);
  const nameField = useRef<HTMLInputElement>(null);
  const access = useQuery({
    queryKey: ['staff-access'],
    queryFn: checkAccess,
    retry: false,
    gcTime: 0,
    networkMode: 'always',
    refetchInterval: (query) => (query.state.data?.kind === 'staff' ? 60_000 : false),
  });
  const session = access.isError ? undefined : access.data;
  const formOpen = challenge && !!session;
  useEffect(() => {
    if (formOpen) nameField.current?.focus();
  }, [formOpen]);
  useEffect(() => {
    if (busy || !notice) return;
    if (formOpen) nameField.current?.focus();
    else heading.current?.focus();
  }, [busy, notice, formOpen]);
  function closeChallenge() {
    setChallenge(false);
    setNotice(null);
    heading.current?.focus();
  }

  // Keep the factors in uncontrolled fields only. Never pass them through a TanStack mutation cache.
  async function write(event?: FormEvent<HTMLFormElement>) {
    event?.preventDefault();
    if (pending.current) return;
    pending.current = true;
    setBusy(true);
    setNotice(null);
    try {
      const api = sessionClient();
      const started = Date.now();
      let response: Response;
      if (event) {
        const fields = new FormData(event.currentTarget);
        event.currentTarget.reset();
        ({ response } = await api.POST(
          (session?.kind === 'staff' ? session.role === 'VillageAdmin' : mode === 'village')
            ? '/api/v1/admin/workspace/login'
            : '/api/v1/admin/login',
          {
            ...(await staffPostOptions(api)),
            body: {
              name: String(fields.get('name')),
              password: String(fields.get('password')),
              code: String(fields.get('code')),
            },
          },
        ));
      } else {
        ({ response } = await api.POST('/api/v1/admin/logout', await staffPostOptions(api)));
      }
      if (response.status === 204 || (!event && response.status === 401)) {
        if (!event) save(null);
        setFreshUntil(event ? started + 300_000 : 0);
        closeChallenge();
      } else setNotice(response.status >= 500 ? 'unavailable' : 'refused');
    } catch {
      setNotice('unavailable');
    } finally {
      // Even a lost response may have set or revoked the session. Never infer it from the POST.
      await access.refetch();
      pending.current = false;
      setBusy(false);
    }
  }
  const platformPanel = {
    lang,
    freshUntil,
    blocked: busy || formOpen,
    reauth: () => {
      setFreshUntil(0);
      setChallenge(true);
      window.scrollTo(0, 0);
    },
    checkSession: () => void access.refetch(),
  };
  return (
    <main>
      <header>
        <p className="preview">{t.preview}</p>
        <label className="language">
          {t.language}
          <select value={lang} onChange={(e) => setLang(e.target.value === 'te' ? 'te' : 'en')}>
            <option lang="en" value="en">
              English
            </option>
            <option lang="te" value="te">
              తెలుగు
            </option>
          </select>
        </label>
      </header>
      <h1>{t.title}</h1>
      <section aria-labelledby="access">
        <h2 tabIndex={-1} ref={heading} id="access">
          {t.access}
        </h2>
        <p role="status">
          {busy ? (
            t.busy
          ) : access.isError ? (
            t.unavailable
          ) : !session ? (
            t.checking
          ) : session.kind === 'staff' ? (
            <>
              {session.role === 'VillageAdmin' ? t.village : t.platform}
              <br />
              {t.signedIn}: <strong>{session.name}</strong>
            </>
          ) : (
            t[session.kind]
          )}
        </p>
        {notice && !access.isError && <p role="alert">{t[notice]}</p>}
        {session?.kind === 'staff' && !formOpen && (
          <button onClick={() => setChallenge(true)} disabled={busy}>
            {managementCopy[lang].reauth}
          </button>
        )}
        {formOpen ? (
          <form method="post" autoComplete="off" onSubmit={write}>
            {session.kind !== 'staff' && (
              <label>
                {t.mode}
                <select
                  value={mode}
                  disabled={busy}
                  onChange={(e) => setMode(e.target.value === 'village' ? 'village' : 'platform')}
                >
                  <option value="platform">{t.platform}</option>
                  <option value="village">{t.village}</option>
                </select>
              </label>
            )}
            <p>{t.challenge}</p>
            <label>
              {t.name}
              <input
                ref={nameField}
                name="name"
                disabled={busy}
                autoCapitalize="none"
                spellCheck={false}
                maxLength={64}
                required
              />
            </label>
            <label>
              {t.password}
              <input name="password" disabled={busy} type="password" maxLength={128} required />
            </label>
            <label>
              {t.code}
              <input
                name="code"
                disabled={busy}
                type="password"
                inputMode="numeric"
                pattern="[0-9]{6}"
                maxLength={6}
                required
              />
            </label>
            <div className="buttons">
              <button disabled={busy} type="submit">
                {t.submit}
              </button>
              <button disabled={busy} type="button" onClick={closeChallenge}>
                {t.cancel}
              </button>
            </div>
          </form>
        ) : (
          session &&
          (session.kind === 'staff' ? (
            <button disabled={busy} onClick={() => void write()}>
              {t.logout}
            </button>
          ) : (
            <button
              disabled={busy}
              onClick={() => {
                setNotice(null);
                setChallenge(true);
              }}
            >
              {t.login}
            </button>
          ))
        )}
        <button
          className="secondary"
          disabled={busy || access.isFetching}
          onClick={() => {
            setNotice(null);
            void access.refetch();
          }}
        >
          {t.retry}
        </button>
      </section>
      {session?.kind === 'staff' && session.role === 'VillageAdmin' && (
        <Workspace
          key={session.name}
          actor={session.name}
          lang={lang}
          blocked={busy || formOpen}
          freshUntil={freshUntil}
          reauth={() => {
            setFreshUntil(0);
            setChallenge(true);
            window.scrollTo(0, 0);
          }}
          checkSession={() => void access.refetch()}
        />
      )}
      {session?.kind === 'staff' && session.role === 'PlatformAdmin' && (
        <>
          <Assignments
            key={session.name}
            {...platformPanel}
            saved={saved?.actor === session.name ? saved : null}
            remember={(v) => save(v ? { actor: session.name, ...v } : null)}
          />
          <CommunityLifecycle
            key={`lifecycle:${session.name}`}
            actor={session.name}
            {...platformPanel}
          />
          <PlatformAudit key={`audit:${session.name}`} actor={session.name} {...platformPanel} />
        </>
      )}
      {/* Separate Expo export, outside the Next base path. */}
      {/* eslint-disable-next-line @next/next/no-html-link-for-pages */}
      <a href="/">{t.back}</a>
    </main>
  );
}
export default function OperationsEntry() {
  const [client] = useState(() => new QueryClient());
  return (
    <QueryClientProvider client={client}>
      <Portal />
    </QueryClientProvider>
  );
}
