import { useTranslation } from 'react-i18next';
import { AppText } from './AppText';
import { Button } from './Button';
import { Screen } from './Layout';
export function VillageStatus({ failed, retry }: { failed: boolean; retry: () => void }) {
  const { t } = useTranslation();
  return (
    <Screen>
      <AppText accessibilityLiveRegion="polite">
        {t(failed ? 'village.restoreError' : 'village.checking')}
      </AppText>
      {failed && <Button label={t('common.retry')} onPress={retry} />}
    </Screen>
  );
}
