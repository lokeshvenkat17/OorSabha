'use client';
import { useQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { contactCopy } from './contact-copy';
import {
  basis,
  categories,
  cutoffInstant,
  istInput,
  officialSource,
  ticketPattern,
  validDraft,
  type Draft,
  type StaffContact,
} from './contact-policy';
import { sessionClient, staffPostOptions } from './session';
import type { DetailProps } from './workspace';

const listRoute = '/api/v1/admin/workspace/villages/{villageId}/contacts';
const itemRoute = `${listRoute}/{contactId}` as const;
type Props = DetailProps & { villageName: string };
type Action = 'create' | 'correct' | 'review' | 'publish' | 'withdraw';
type Selection = { action: Action; id: string; snapshot?: StaffContact };
function dateText(value: string, lang: string) {
  const d = new Date(value);
  return Number.isFinite(+d)
    ? d.toLocaleString(lang === 'te' ? 'te-IN' : 'en-IN', { timeZone: 'Asia/Kolkata' }) + ' IST'
    : '—';
}
function Facts({ row, lang }: { row: StaffContact; lang: Props['lang'] }) {
  const t = contactCopy[lang],
    c = row.contact;
  const state = (['draft', 'reviewed', 'published', 'withdrawn'] as const).find(
    (s) => s === row.state,
  );
  return (
    <>
      <p>
        {t.category}: {t.categories[categories.find((k) => k === c.category)!] ?? '—'} ·{' '}
        {t.landline}: {c.officeLandline}
      </p>
      <p>
        {t.status}: {state ? t[state] : '—'} · {t.revision} {row.revision} · {t.version}{' '}
        {row.version}
      </p>
      <p>
        {t.basis}
        <br />
        {t.source}:{' '}
        {officialSource(c.sourceUrl) ? (
          <a href={c.sourceUrl} target="_blank" rel="noopener noreferrer">
            {c.sourceUrl}
          </a>
        ) : (
          '—'
        )}
      </p>
      <p>
        {row.reviewedAt && (
          <>
            {t.reviewedAt}: {dateText(row.reviewedAt, lang)}
            <br />
          </>
        )}
        {t.nextReview}: {dateText(c.nextReviewAt, lang)}
        <br />
        {t.expiry}: {dateText(c.expiresAt, lang)}
      </p>
    </>
  );
}
export function Contacts(props: Props) {
  const { lang, actor, villageId, blocked, lostScope } = props,
    t = contactCopy[lang];
  const [trail, setTrail] = useState<string[]>([]);
  const cursor = trail.at(-1);
  const [selection, edit] = useState<Selection | null>(null);
  const [saved, confirm] = useState(false);
  // Preserve the create UUID across uncertain responses. Retrying expectedVersion 0 cannot create a second row.
  const newId = useRef<string | null>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const list = useQuery({
    queryKey: ['workspace', actor, villageId, 'contacts', cursor ?? null],
    retry: false,
    gcTime: 0,
    networkMode: 'always',
    queryFn: async ({ signal }) => {
      const r = await sessionClient().GET(listRoute, {
        params: { path: { villageId }, query: { limit: 10, cursor } },
        signal: AbortSignal.any([signal, AbortSignal.timeout(15000)]),
      });
      if ([401, 403, 404].includes(r.response.status) && !signal.aborted)
        lostScope(r.response.status);
      if (!r.data || (r.data.page.hasMore && !r.data.page.nextCursor))
        throw new Error('unavailable');
      return r.data;
    },
  });
  const [clock, setClock] = useState(Date.now);
  const asOf = Math.max(clock, list.dataUpdatedAt);
  const cutoffs =
    list.data?.items.map((row) =>
      Math.min(Date.parse(row.contact.nextReviewAt), Date.parse(row.contact.expiresAt)),
    ) ?? [];
  const nextCutoff = Math.min(...cutoffs.filter((time) => time > asOf));
  useEffect(() => {
    if (!Number.isFinite(nextCutoff)) return;
    const timer = setTimeout(
      () => setClock(Date.now()),
      Math.max(1, Math.min(86400000, nextCutoff - Date.now())),
    );
    return () => clearTimeout(timer);
  }, [nextCutoff, clock]);
  function open(action: Action, row?: StaffContact) {
    if (list.data?.items.some((r) => r.contactId === newId.current)) newId.current = null;
    confirm(false);
    edit({ action, id: row?.contactId ?? (newId.current ??= crypto.randomUUID()), snapshot: row });
  }
  function close() {
    edit(null);
    heading.current?.focus();
  }
  return (
    <section className="office-contacts" aria-labelledby="contacts-heading">
      <h3 id="contacts-heading" ref={heading} tabIndex={-1}>
        {t.title}: {props.villageName}
      </h3>
      <p>{t.policy}</p>
      <p>{t.workflow}</p>
      {saved && <p role="status">{t.saved}</p>}
      {selection ? (
        <Command
          key={`${selection.id}:${selection.action}`}
          {...props}
          selection={selection}
          close={close}
          reload={() => {
            close();
            void list.refetch();
          }}
          done={() => {
            if (selection.action === 'create') newId.current = null;
            close();
            confirm(true);
            void list.refetch();
          }}
        />
      ) : list.isFetching || list.isPending ? (
        <p role="status">{t.loading}</p>
      ) : list.isError ? (
        <>
          <p role="alert">{t.unavailable}</p>
          <button disabled={blocked} onClick={() => void list.refetch()}>
            {t.reload}
          </button>
          {cursor && (
            <button disabled={blocked} onClick={() => setTrail([])}>
              {t.first}
            </button>
          )}
        </>
      ) : (
        <>
          <div className="buttons">
            <button disabled={blocked} onClick={() => open('create')}>
              {t.new}
            </button>
            <button disabled={blocked} onClick={() => void list.refetch()}>
              {t.reload}
            </button>
          </div>
          {!list.data.items.length && <p>{t.empty}</p>}
          {list.data.items.map((row) => {
            const expired =
              Math.min(Date.parse(row.contact.nextReviewAt), Date.parse(row.contact.expiresAt)) <=
              asOf;
            return (
              <article key={row.contactId} aria-label={row.contact.institution}>
                <h4>{row.contact.institution}</h4>
                <Facts row={row} lang={lang} />
                {expired && <p>{t.expired}</p>}
                <div className="buttons">
                  <button disabled={blocked} onClick={() => open('correct', row)}>
                    {t.correct}
                  </button>
                  {row.state === 'draft' && !expired && (
                    <button disabled={blocked} onClick={() => open('review', row)}>
                      {t.review}
                    </button>
                  )}
                  {row.state === 'reviewed' && !expired && (
                    <button disabled={blocked} onClick={() => open('publish', row)}>
                      {t.publish}
                    </button>
                  )}
                  {row.state !== 'withdrawn' && (
                    <button disabled={blocked} onClick={() => open('withdraw', row)}>
                      {t.withdraw}
                    </button>
                  )}
                </div>
              </article>
            );
          })}
          <div className="buttons">
            {cursor && (
              <button disabled={blocked} onClick={() => setTrail(trail.slice(0, -1))}>
                {t.previous}
              </button>
            )}
            {list.data.page.hasMore && (
              <button
                disabled={blocked}
                onClick={() => setTrail([...trail, list.data.page.nextCursor!])}
              >
                {t.next}
              </button>
            )}
          </div>
        </>
      )}
    </section>
  );
}
function Command({
  selection,
  close,
  done,
  reload,
  ...props
}: Props & { selection: Selection; close: () => void; done: () => void; reload: () => void }) {
  const { action, snapshot } = selection,
    t = contactCopy[props.lang],
    fields = snapshot?.contact;
  const draft = action === 'create' || action === 'correct';
  const [form, setForm] = useState({
    category: fields?.category ?? categories[0]!,
    institution: fields?.institution ?? '',
    officeLandline: fields?.officeLandline ?? '',
    sourceUrl: fields?.sourceUrl ?? '',
    nextReviewAt: istInput(fields?.nextReviewAt),
    expiresAt: istInput(fields?.expiresAt),
    reason: '',
  });
  type Notice = 'denied' | 'unknown' | 'stale' | 'invalid' | 'independent' | 'tooLate';
  const [notice, say] = useState<Notice | null>(null),
    [busy, setBusy] = useState(false);
  const active = useRef(false);
  const pending = useRef(false),
    heading = useRef<HTMLHeadingElement>(null),
    alert = useRef<HTMLParagraphElement>(null);
  useEffect(() => {
    active.current = true;
    heading.current?.focus();
    return () => {
      active.current = false;
    };
  }, []);
  useEffect(() => {
    if (notice) alert.current?.focus();
  }, [notice]);
  const locked = notice !== null && notice !== 'invalid';
  const label = action === 'correct' ? t.saveCorrection : t[action];
  function input(key: keyof typeof form) {
    return {
      value: form[key],
      onChange: (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value }),
      required: true,
    };
  }
  async function submit(e: FormEvent) {
    e.preventDefault();
    if (locked || pending.current || props.blocked) return;
    const body = { reason: form.reason, expectedVersion: snapshot?.version ?? 0 };
    const draftBody: Draft = {
      ...form,
      ...body,
      publicationBasis: basis,
      nextReviewAt: cutoffInstant(form.nextReviewAt, fields?.nextReviewAt),
      expiresAt: cutoffInstant(form.expiresAt, fields?.expiresAt),
    };
    if (!ticketPattern.test(body.reason) || (draft && !validDraft(draftBody, new Date()))) {
      say('invalid');
      return;
    }
    if (Date.now() >= props.freshUntil) {
      props.reauth();
      return;
    }
    pending.current = true;
    setBusy(true);
    say(null);
    try {
      const api = sessionClient();
      const options = {
        ...(await staffPostOptions(api)),
        params: { path: { villageId: props.villageId, contactId: selection.id } },
      };
      // The operator may have switched villages or signed out during the CSRF request.
      if (!active.current) return;
      const r = draft
        ? await api.PUT(`${itemRoute}/draft`, { ...options, body: draftBody })
        : await api.POST(`${itemRoute}/${action}`, { ...options, body });
      if (!active.current) return;
      if (r.response.ok && r.data?.contactId === selection.id) done();
      else if (r.response.status === 401 || r.response.status === 404)
        props.lostScope(r.response.status);
      else if (r.response.status === 403 && r.error?.code === 'recent_auth_required')
        props.reauth();
      else if (r.response.status === 403)
        say(r.error?.code === 'independent_review_required' ? 'independent' : 'denied');
      else if (r.response.status === 409)
        say(r.error?.code === 'contact_expired' ? 'tooLate' : 'stale');
      else say(r.response.status === 400 ? 'invalid' : 'unknown');
    } catch {
      say('unknown');
    } finally {
      pending.current = false;
      setBusy(false);
    }
  }
  return (
    <form onSubmit={submit} autoComplete="off">
      <h4 tabIndex={-1} ref={heading}>
        {action === 'create' ? t.new : t[action]}: {props.villageName}
      </h4>
      {snapshot && (
        <>
          <strong>{snapshot.contact.institution}</strong>
          <Facts row={snapshot} lang={props.lang} />
        </>
      )}
      <fieldset disabled={props.blocked || busy || locked}>
        <legend>{label}</legend>
        {draft ? (
          <>
            {snapshot && <p>{t.correctionHelp}</p>}
            <label>
              {t.category}
              <select aria-label={t.category} {...input('category')}>
                {categories.map((c) => (
                  <option key={c} value={c}>
                    {t.categories[c]}
                  </option>
                ))}
              </select>
            </label>
            <label>
              {t.institution}
              <input {...input('institution')} maxLength={120} />
            </label>
            <label>
              {t.landline}
              <input type="tel" {...input('officeLandline')} maxLength={15} />
            </label>
            <label>
              {t.source}
              <input type="url" {...input('sourceUrl')} maxLength={256} />
            </label>
            <p>{t.sourceHelp}</p>
            <p>{t.basis}</p>
            <label>
              {t.nextReview} (IST)
              <input type="datetime-local" step="1" {...input('nextReviewAt')} />
            </label>
            <label>
              {t.expiry} (IST)
              <input type="datetime-local" step="1" {...input('expiresAt')} />
            </label>
            <p>{t.dateHelp}</p>
          </>
        ) : (
          <p>{t[`${action}Help`]}</p>
        )}
        <label>
          {t.reason}
          <input {...input('reason')} maxLength={64} aria-describedby="contact-ticket" />
        </label>
        <p id="contact-ticket">{t.reasonHelp}</p>
        <button type="submit">{label}</button>
      </fieldset>
      {busy && <p role="status">{t.saving}</p>}
      {notice && (
        <p role="alert" ref={alert} tabIndex={-1}>
          {t[notice]}
        </p>
      )}
      {locked ? (
        <button type="button" disabled={props.blocked} onClick={reload}>
          {t.reload}
        </button>
      ) : (
        <button type="button" disabled={props.blocked || busy} onClick={close}>
          {t.cancel}
        </button>
      )}
    </form>
  );
}
