import { useLocalSearchParams } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { validCursor } from '../../../src/api/announcements';
import { Screen } from '../../../src/components/Layout';
import { EmptyState, PageHeader } from '../../../src/components/Sections';
import { PublishedNotices } from '../../../src/components/PublishedNotices';
import { useVillageContext } from '../../../src/state/VillageContext';
export default function AnnouncementDetailScreen() {
  const { t } = useTranslation(),
    { id, cursor } = useLocalSearchParams<{ id: string; cursor?: string }>(),
    { villageId } = useVillageContext();
  return (
    <Screen>
      <PageHeader title={t('announcements.title')} back={{ fallback: '/announcements' }} />
      {villageId &&
      typeof id === 'string' &&
      id &&
      (cursor === undefined || validCursor(cursor)) ? (
        <PublishedNotices village={villageId} detail={id} fromCursor={cursor} />
      ) : (
        <EmptyState message={t('notice.unavailable')} />
      )}
    </Screen>
  );
}
