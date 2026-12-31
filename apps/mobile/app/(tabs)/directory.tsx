import { useIsFocused } from 'expo-router';
import { useEffect, useState } from 'react';
import { AppState } from 'react-native';
import { useTranslation } from 'react-i18next';
import { useVillageDescription } from '../../src/api/oorsabha';
import { AppText } from '../../src/components/AppText';
import { Button } from '../../src/components/Button';
import { Screen } from '../../src/components/Layout';
import { PublicContacts } from '../../src/components/PublicContacts';
import { PageHeader } from '../../src/components/Sections';
import { useSelectedVillage } from '../../src/state/useSelectedVillage';

export default function DirectoryScreen() {
  const { t } = useTranslation();
  const village = useSelectedVillage();
  const description = useVillageDescription(village?.id ?? null);
  const focused = useIsFocused();
  const [foreground, setForeground] = useState(AppState.currentState !== 'background');
  useEffect(() => {
    const sub = AppState.addEventListener('change', (state) => setForeground(state === 'active'));
    return () => sub.remove();
  }, []);
  if (!village) return null;
  return (
    <Screen>
      <PageHeader title={t('directory.title')} back={{ fallback: '/home' }} />
      <AppText accessibilityRole="header" variant="heading">
        {t('directory.description')}
      </AppText>
      <AppText accessibilityLiveRegion="polite">
        {description.isError || description.isPaused
          ? t('directory.descriptionError')
          : description.isPending
            ? t('common.loading')
            : description.data || t('directory.descriptionEmpty')}
      </AppText>
      {(description.isError || description.isPaused) && (
        <Button
          label={t('common.retry')}
          disabled={description.isFetching}
          onPress={() => void description.refetch()}
        />
      )}
      {focused && foreground && <PublicContacts key={village.id} villageId={village.id} />}
    </Screen>
  );
}
