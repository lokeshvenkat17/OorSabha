import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { meKey } from '../api/account';
import {
  ownKey,
  reasons,
  statuses,
  useMine,
  writeNotice,
  type NoticeWrite,
  type Submission,
} from '../api/announcements';
import type { Scope } from '../api/communityText';
import { ApiError } from '../api/http';
import { formatDate, formatTime } from '../i18n/format';
import { isLang } from '../i18n/languages';
import { useLang } from '../i18n/useLang';
import { AppText } from './AppText';
import { Button } from './Button';
import { Card } from './Card';
import { failureKey, Status } from './CommunityWrite';
import { Row } from './Layout';
import { NoticeEditor, type Send } from './NoticeEditor';
import { NoticeError, NoticePaging, useDeadline, useNoticeVisible } from './NoticePage';

export function MyNotices({ scope }: { scope: Scope }) {
  const visible = useNoticeVisible();
  return visible ? <Mine key={JSON.stringify(ownKey(scope))} scope={scope} /> : null;
}
function Mine({ scope }: { scope: Scope }) {
  const { t } = useTranslation(),
    client = useQueryClient();
  const [trail, setTrail] = useState<string[]>([]),
    cursor = trail.at(-1),
    page = useMine(scope, cursor);
  const [creating, setCreating] = useState(false),
    [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<
    ReturnType<typeof failureKey> | 'notice.conflict' | 'notice.updated' | null
  >(null);
  const active = useRef<AbortController | null>(null);
  useEffect(() => () => active.current?.abort(), []);
  const reload = () => client.invalidateQueries({ queryKey: ownKey(scope) });
  const send: Send = async (command: NoticeWrite, done) => {
    if (active.current) return;
    const controller = new AbortController();
    active.current = controller;
    setBusy(true);
    setMessage(null);
    try {
      await writeNotice(scope, command, controller.signal);
      if (controller.signal.aborted) return;
      done?.();
      if (command.kind === 'create') setTrail([]);
      await reload();
      if (!controller.signal.aborted) setMessage('notice.updated');
    } catch (error) {
      if (controller.signal.aborted) return;
      if (error instanceof ApiError && [401, 403, 404].includes(error.status)) {
        client.setQueryData([...ownKey(scope), cursor ?? null], { denied: error.status });
        setCreating(false);
        if (error.status === 401) void client.invalidateQueries({ queryKey: meKey });
      } else {
        setMessage(
          error instanceof ApiError && error.status === 409 ? 'notice.conflict' : failureKey(error),
        );
        if (error instanceof ApiError && error.status === 409) await reload();
      }
    } finally {
      active.current = null;
      if (!controller.signal.aborted) setBusy(false);
    }
  };
  if (page.isError || page.isPaused || (page.data && 'denied' in page.data))
    return (
      <NoticeError
        error={
          page.data && 'denied' in page.data
            ? new ApiError(page.data.denied, { code: 'unavailable' })
            : page.error
        }
        retry={() => void page.refetch()}
        first={cursor ? () => setTrail([]) : undefined}
      />
    );
  if (!page.data || page.isFetching) return <Status message={t('common.loading')} />;
  const info = page.data.page;
  return (
    <>
      {creating ? (
        <NoticeEditor busy={busy} send={send} close={() => setCreating(false)} />
      ) : (
        <Button label={t('notice.new')} disabled={busy} onPress={() => setCreating(true)} />
      )}
      {busy && <Status message={t('participation.sending')} />}
      {message && <Status message={t(message)} />}
      <AppText variant="heading">{t('notice.history')}</AppText>
      {page.data.items.length === 0 && <AppText>{t('notice.noHistory')}</AppText>}
      {page.data.items.map((row) => (
        <SubmissionCard key={`${row.id}:${row.version}`} item={row} send={send} busy={busy} />
      ))}
      {!busy && (
        <NoticePaging
          previous={cursor ? () => setTrail(trail.slice(0, -1)) : undefined}
          next={info.hasMore ? () => setTrail([...trail, info.nextCursor!]) : undefined}
          reload={() => void page.refetch()}
        />
      )}
    </>
  );
}
function SubmissionCard({ item, busy, send }: { item: Submission; busy: boolean; send: Send }) {
  const { t } = useTranslation(),
    lang = useLang();
  const [panel, setPanel] = useState<'edit' | 'cancel' | null>(null);
  const status = statuses.find((k) => k === item.status)!,
    reason = reasons.find((k) => k === item.rejectionReason);
  const editable = status === 'draft' || status === 'rejected',
    cancellable = editable || status === 'submitted' || status === 'approved';
  const expiry = item.fields.expiresAt ? Date.parse(item.fields.expiresAt) : Infinity,
    now = useDeadline([expiry]);
  const language = isLang(item.fields.language) ? item.fields.language : undefined;
  const stamp = (s: string) => `${formatDate(s, lang)}, ${formatTime(s, lang)} IST`;
  function transition(kind: 'cancel' | 'submit') {
    void send({ kind, id: item.id, input: { expectedVersion: item.version } }, () =>
      setPanel(null),
    );
  }
  return (
    <Card>
      <AppText variant="heading" lang={language}>
        {item.fields.title}
      </AppText>
      <AppText>
        {t(`notice.status.${status}`)} · {stamp(item.createdAt)}
      </AppText>
      <AppText lang={language}>{item.fields.body}</AppText>
      {item.fields.effectiveAt && (
        <AppText>{t('notice.starts', { date: stamp(item.fields.effectiveAt) })}</AppText>
      )}
      {item.fields.expiresAt && (
        <AppText>{t('announcements.validUntil', { date: stamp(item.fields.expiresAt) })}</AppText>
      )}
      {reason && <AppText>{t('notice.reason', { reason: t(`notice.reasons.${reason}`) })}</AppText>}
      {panel === 'edit' ? (
        <NoticeEditor item={item} busy={busy} send={send} close={() => setPanel(null)} />
      ) : panel === 'cancel' ? (
        <>
          <AppText>{t('notice.cancelPrompt')}</AppText>
          <Row>
            <Button
              label={t('notice.confirmCancel')}
              disabled={busy}
              onPress={() => transition('cancel')}
            />
            <Button
              variant="secondary"
              label={t('common.close')}
              disabled={busy}
              onPress={() => setPanel(null)}
            />
          </Row>
        </>
      ) : (
        <Row>
          {editable && (
            <Button
              variant="secondary"
              label={t('notice.edit')}
              disabled={busy}
              onPress={() => setPanel('edit')}
            />
          )}
          {status === 'draft' && expiry > now && (
            <Button
              label={t('notice.submit')}
              disabled={busy}
              onPress={() => transition('submit')}
            />
          )}
          {cancellable && (
            <Button
              variant="secondary"
              label={t('notice.cancel')}
              disabled={busy}
              onPress={() => setPanel('cancel')}
            />
          )}
        </Row>
      )}
    </Card>
  );
}
