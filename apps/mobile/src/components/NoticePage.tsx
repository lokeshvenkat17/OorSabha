import { useEffect, useState, useSyncExternalStore } from 'react';
import { onlineManager } from '@tanstack/react-query';
import { useIsFocused } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { AppState } from 'react-native';
import { ApiError } from '../api/http';
import { Button } from './Button';
import { Status, failureKey } from './CommunityWrite';
import { Row } from './Layout';

export function useNoticeVisible() {
  const focused = useIsFocused();
  const [active, setActive] = useState(AppState.currentState !== 'background');
  useEffect(() => {
    const sub = AppState.addEventListener('change', (state) => setActive(state === 'active'));
    return () => sub.remove();
  }, []);
  return active && focused;
}
// Refresh local visibility at the expiry instant, without polling a sleeping server.
export function useDeadline(boundaries: readonly number[], updatedAt = 0) {
  const [tick, setTick] = useState(Date.now);
  const now = Math.max(tick, updatedAt);
  const deadline = Math.min(...boundaries.filter((v) => v > now));
  useEffect(() => {
    if (!Number.isFinite(deadline) || deadline <= tick) return;
    const timer = setTimeout(
      () => setTick(Date.now()),
      Math.min(86400000, Math.max(1, deadline - Date.now())),
    );
    return () => clearTimeout(timer);
  }, [deadline, tick]);
  return now;
}
export function useOnline() {
  return useSyncExternalStore(
    onlineManager.subscribe,
    () => onlineManager.isOnline(),
    () => true,
  );
}
export function NoticeError({
  error,
  retry,
  first,
  stale,
}: {
  error: unknown;
  retry: () => void;
  first?: () => void;
  stale?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <>
      <Status
        message={t(
          stale
            ? 'notice.stale'
            : error instanceof ApiError && [401, 403, 404].includes(error.status)
              ? 'notice.unavailable'
              : failureKey(error),
        )}
      />
      <Row>
        <Button label={t('common.retry')} onPress={retry} />
        {first && <Button label={t('notice.first')} onPress={first} />}
      </Row>
    </>
  );
}
export function NoticePaging({
  previous,
  next,
  reload,
}: {
  previous?: () => void;
  next?: () => void;
  reload: () => void;
}) {
  const { t } = useTranslation();
  return (
    <Row>
      {previous && <Button variant="secondary" label={t('notice.previous')} onPress={previous} />}
      {next && <Button variant="secondary" label={t('notice.next')} onPress={next} />}
      <Button variant="secondary" label={t('notice.refresh')} onPress={reload} />
    </Row>
  );
}
