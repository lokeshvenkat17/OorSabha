import { onlineManager } from '@tanstack/react-query';
import { useEffect, useState, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { Linking } from 'react-native';
import { cutoff, officeCategory, usePublicContacts, type PublicContact } from '../api/contacts';
import { ApiError } from '../api/http';
import { formatDate, formatTime } from '../i18n/format';
import { useLang } from '../i18n/useLang';
import { AppText } from './AppText';
import { Button } from './Button';
import { Card } from './Card';
import { CardGrid, Row } from './Layout';
import { Touchable } from './Touchable';
import { colors } from '../theme/tokens';

function Office({ row }: { row: PublicContact }) {
  const { t } = useTranslation(),
    lang = useLang(),
    c = row.contact;
  const [linkError, setLinkError] = useState(false);
  const stamp = (iso: string) => `${formatDate(iso, lang)}, ${formatTime(iso, lang)} IST`;
  return (
    <Card>
      <AppText accessibilityRole="header" variant="heading">
        {c.institution}
      </AppText>
      <AppText>{t(`contacts.categories.${officeCategory(c.category)!}`)}</AppText>
      <AppText selectable>{t('contacts.line', { number: c.officeLandline })}</AppText>
      <AppText>{t('contacts.basis')}</AppText>
      <Touchable
        role="link"
        label={t('contacts.source', { url: c.sourceUrl })}
        onPress={() => {
          setLinkError(false);
          void Linking.openURL(c.sourceUrl).catch(() => setLinkError(true));
        }}
      >
        <AppText color={colors.primary} style={{ textDecorationLine: 'underline' }}>
          {t('contacts.source', { url: c.sourceUrl })}
        </AppText>
      </Touchable>
      {linkError && <AppText accessibilityRole="alert">{t('contacts.linkError')}</AppText>}
      <AppText>{t('contacts.reviewed', { date: stamp(row.reviewedAt) })}</AppText>
      <AppText>{t('contacts.nextReview', { date: stamp(c.nextReviewAt) })}</AppText>
      <AppText>{t('contacts.expires', { date: stamp(c.expiresAt) })}</AppText>
    </Card>
  );
}
export function PublicContacts({ villageId }: { villageId: string }) {
  const lang = useLang(),
    { t } = useTranslation();
  const [trail, setTrail] = useState<string[]>([]),
    cursor = trail.at(-1);
  const read = usePublicContacts(villageId, lang, cursor);
  const online = useSyncExternalStore(
    onlineManager.subscribe,
    () => onlineManager.isOnline(),
    () => true,
  );
  const stale = read.isSuccess && read.isStale;
  const [now, setNow] = useState(Date.now);
  const rows =
    read.data?.items.filter((row) => cutoff(row) > Math.max(now, read.dataUpdatedAt)) ?? [];
  // Even while a page stays open, stop displaying a line at the earlier cutoff.
  const boundary = Math.min(...rows.map(cutoff));
  useEffect(() => {
    if (!Number.isFinite(boundary)) return;
    const timer = setTimeout(
      () => setNow(Date.now()),
      Math.max(1, Math.min(boundary - Date.now(), 86400000)),
    );
    return () => clearTimeout(timer);
  }, [boundary, now]);
  const status = read.error instanceof ApiError ? read.error.status : 0;
  return (
    <>
      <AppText accessibilityRole="header" variant="heading">
        {t('contacts.title')}
      </AppText>
      <AppText>{t('contacts.policy')}</AppText>
      {read.isFetching || read.isPending ? (
        <AppText accessibilityLiveRegion="polite">{t('common.loading')}</AppText>
      ) : read.isError || read.isPaused || !online || stale ? (
        <>
          <AppText accessibilityRole="alert">
            {t(
              !online
                ? 'contacts.failed'
                : stale
                  ? 'contacts.stale'
                  : status === 404 || status === 403 || status === 401
                    ? 'contacts.unavailable'
                    : status === 429
                      ? 'contacts.limited'
                      : 'contacts.failed',
            )}
          </AppText>
          <Button label={t('contacts.refresh')} onPress={() => void read.refetch()} />
          {cursor && <Button label={t('contacts.first')} onPress={() => setTrail([])} />}
        </>
      ) : (
        <>
          <AppText accessibilityLiveRegion="polite">
            {t('contacts.page', { page: trail.length + 1 })}
          </AppText>
          {rows.length ? (
            <CardGrid>
              {rows.map((row) => (
                <Office key={row.contactId} row={row} />
              ))}
            </CardGrid>
          ) : (
            <AppText accessibilityLiveRegion="polite">{t('contacts.empty')}</AppText>
          )}
          <Row>
            {cursor && (
              <Button label={t('contacts.previous')} onPress={() => setTrail(trail.slice(0, -1))} />
            )}
            {read.data.page.hasMore && (
              <Button
                label={t('contacts.next')}
                onPress={() => setTrail([...trail, read.data.page.nextCursor!])}
              />
            )}
            <Button
              variant="secondary"
              label={t('contacts.refresh')}
              onPress={() => void read.refetch()}
            />
          </Row>
        </>
      )}
    </>
  );
}
