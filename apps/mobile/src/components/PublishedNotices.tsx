import { ApiError } from '../api/http';
import { useRouter } from 'expo-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { current, useReleased } from '../api/announcements';
import { formatDate, formatTime } from '../i18n/format';
import { isLang } from '../i18n/languages';
import { useLang } from '../i18n/useLang';
import { AppText } from './AppText';
import { Card } from './Card';
import { Status } from './CommunityWrite';
import { NoticeError, NoticePaging, useDeadline, useNoticeVisible, useOnline } from './NoticePage';
import { EmptyState } from './Sections';

type Props = { village: string; highlights?: boolean; detail?: string; fromCursor?: string };
export function PublishedNotices(props: Props) {
  const visible = useNoticeVisible();
  return visible ? (
    <PublishedPage
      key={JSON.stringify([props.village, props.detail, props.fromCursor])}
      {...props}
    />
  ) : null;
}
function PublishedPage({ village, highlights, detail, fromCursor }: Props) {
  const { t } = useTranslation(),
    router = useRouter(),
    lang = useLang();
  const [trail, setTrail] = useState<string[]>([]),
    cursor = fromCursor ?? trail.at(-1);
  const read = useReleased(village, cursor, detail);
  const rows = read.data?.items ?? [];
  const staleAt = read.dataUpdatedAt + 5 * 60_000;
  const times = rows
    .flatMap((r) => [r.fields.effectiveAt, r.fields.expiresAt])
    .filter((s): s is string => !!s)
    .map(Date.parse);
  const now = useDeadline([...times, staleAt], read.dataUpdatedAt);
  const stale = read.isSuccess && now >= staleAt;
  const online = useOnline();
  if (read.isError || read.isPaused || !online || stale)
    return (
      <NoticeError
        error={!online ? new ApiError(0, { code: 'offline' }) : read.error}
        stale={online && stale}
        retry={() => void read.refetch()}
        first={trail.length ? () => setTrail([]) : undefined}
      />
    );
  if (!read.data || read.isFetching) return <Status message={t('common.loading')} />;
  const active = rows
    .filter((r) => current(r, now) && (detail === undefined || r.id === detail))
    .slice(0, highlights ? 3 : undefined);
  const stamp = (s: string) => `${formatDate(s, lang)}, ${formatTime(s, lang)} IST`;
  return (
    <>
      {active.length === 0 && (
        <EmptyState message={t(detail ? 'notice.unavailable' : 'home.noAnnouncements')} />
      )}
      {active.map((r) => {
        const f = r.fields,
          language = isLang(f.language) ? f.language : undefined;
        return (
          <Card
            key={r.id}
            label={t('a11y.viewDetails', { title: f.title })}
            onPress={
              detail
                ? undefined
                : () =>
                    router.push({
                      pathname: '/announcement/[id]',
                      params: { id: r.id, ...(cursor ? { cursor } : {}) },
                    })
            }
          >
            <AppText variant="heading" lang={language}>
              {f.title}
            </AppText>
            <AppText>
              {t('notice.source')} · {t('announcements.published', { date: stamp(r.publishedAt) })}
            </AppText>
            {language && language !== lang && (
              <AppText>
                {t('announcements.languageFallback', { language: t(`languages.${language}`) })}
              </AppText>
            )}
            <AppText lang={language} numberOfLines={detail ? undefined : 2}>
              {f.body}
            </AppText>
            {f.effectiveAt && (
              <AppText>{t('notice.starts', { date: stamp(f.effectiveAt) })}</AppText>
            )}
            {f.expiresAt && (
              <AppText>{t('announcements.validUntil', { date: stamp(f.expiresAt) })}</AppText>
            )}
          </Card>
        );
      })}
      {!highlights && (
        <NoticePaging
          previous={trail.length ? () => setTrail(trail.slice(0, -1)) : undefined}
          next={
            !detail && read.data.page.hasMore
              ? () => setTrail([...trail, read.data.page.nextCursor!])
              : undefined
          }
          reload={() => void read.refetch()}
        />
      )}
    </>
  );
}
