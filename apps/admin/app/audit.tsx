'use client';
import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { auditCopy } from './audit-copy';
import { sessionClient } from './session';

type Props = {
  actor: string;
  villageId?: string;
  lang: keyof typeof auditCopy;
  blocked: boolean;
  lostScope: (status: number) => void;
};
export function AuditPanel(props: Props) {
  const [open, toggle] = useState(false);
  const t = auditCopy[props.lang];
  return (
    <section aria-label={t.title}>
      <h3>{t.title}</h3>
      <button
        type="button"
        aria-expanded={open}
        disabled={props.blocked}
        onClick={() => toggle(!open)}
      >
        {open ? t.close : t.open}
      </button>
      {open && !props.blocked && (
        <AuditPage key={JSON.stringify([props.actor, props.villageId])} {...props} />
      )}
    </section>
  );
}
function AuditPage({ actor, villageId, lang, lostScope }: Props) {
  const [cursor, setCursor] = useState<string>();
  const t = auditCopy[lang];
  const read = useQuery({
    queryKey: ['audit', actor, villageId ?? null, cursor ?? null],
    retry: false,
    gcTime: 0,
    networkMode: 'always',
    queryFn: async ({ signal }) => {
      const api = sessionClient();
      const options = { signal: AbortSignal.any([signal, AbortSignal.timeout(15000)]) };
      const query = { cursor };
      const result =
        villageId === undefined
          ? await api.GET('/api/v1/admin/audit', { ...options, params: { query } })
          : await api.GET('/api/v1/admin/workspace/villages/{villageId}/audit', {
              ...options,
              params: { query, path: { villageId } },
            });
      if ([401, 403, 404].includes(result.response.status)) lostScope(result.response.status);
      if (!result.data) throw new Error('audit_unavailable');
      return result.data;
    },
  });
  const format = new Intl.DateTimeFormat(lang === 'te' ? 'te-IN' : 'en-IN', {
    dateStyle: 'medium',
    timeStyle: 'short',
    timeZone: 'Asia/Kolkata',
  });
  return (
    <>
      {read.isFetching ? (
        <p role="status">{t.busy}</p>
      ) : read.isError || !read.data ? (
        <>
          <p role="alert">{t.error}</p>
          <button onClick={() => void read.refetch()}>{t.retry}</button>
        </>
      ) : (
        <>
          {read.data.items.length === 0 ? (
            <p role="status">{t.empty}</p>
          ) : (
            <ol>
              {read.data.items.map(({ kind, occurredAt }, i) => (
                <li key={`${occurredAt}:${i}`}>
                  {Object.hasOwn(t.kinds, kind)
                    ? t.kinds[kind as keyof typeof t.kinds]
                    : t.fallback}
                  {' · '}
                  <time dateTime={occurredAt}>{format.format(new Date(occurredAt))} IST</time>
                </li>
              ))}
            </ol>
          )}
          {read.data.page.nextCursor && (
            <button onClick={() => setCursor(read.data.page.nextCursor!)}>{t.next}</button>
          )}
        </>
      )}
      {cursor && <button onClick={() => setCursor(undefined)}>{t.first}</button>}
    </>
  );
}
