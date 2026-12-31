import { useTranslation } from 'react-i18next';
import { Screen } from '../../src/components/Layout';
import { PageHeader } from '../../src/components/Sections';
import { PublishedNotices } from '../../src/components/PublishedNotices';
import { useVillageContext } from '../../src/state/VillageContext';
export default function AnnouncementsScreen() {
  const { t } = useTranslation(),
    { villageId } = useVillageContext();
  return (
    <Screen>
      <PageHeader title={t('announcements.title')} back={{ fallback: '/home' }} />
      {villageId && <PublishedNotices village={villageId} />}
    </Screen>
  );
}
