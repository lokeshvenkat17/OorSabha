import '../src/i18n';

import { Ionicons } from '@expo/vector-icons';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useFonts } from 'expo-font';
import { Stack } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { useTranslation } from 'react-i18next';
import { StyleSheet, View } from 'react-native';

import { AppText } from '../src/components/AppText';
import { ContentProvider } from '../src/data/ContentProvider';
import { DemoStateProvider, useDemo } from '../src/state/DemoStateProvider';
import { VillageProvider } from '../src/state/VillageContext';
import { colors } from '../src/theme/tokens';

const queryClient = new QueryClient();

/**
 * The navigator is always mounted so Expo Router keeps the incoming URL (a deep link or reload on
 * /events must land on /events). While stored state and the icon font load, a loading view covers it.
 */
function Shell() {
  const { t } = useTranslation();
  const { ready } = useDemo();
  const [fontsLoaded, fontError] = useFonts(Ionicons.font);
  const loaded = ready && (fontsLoaded || fontError);
  return (
    <>
      <StatusBar style="dark" />
      <Stack
        screenOptions={{ headerShown: false, contentStyle: { backgroundColor: colors.background } }}
      />
      {loaded ? null : (
        <View style={[StyleSheet.absoluteFill, styles.loading]}>
          <AppText variant="title" color={colors.primary}>
            {t('app.name')}
          </AppText>
        </View>
      )}
    </>
  );
}

export default function RootLayout() {
  return (
    <QueryClientProvider client={queryClient}>
      <ContentProvider>
        <DemoStateProvider>
          <VillageProvider>
            <Shell />
          </VillageProvider>
        </DemoStateProvider>
      </ContentProvider>
    </QueryClientProvider>
  );
}

const styles = StyleSheet.create({
  loading: {
    flex: 1,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: colors.background,
  },
});
