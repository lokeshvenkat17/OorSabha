import { useLocalSearchParams, useRouter } from 'expo-router';
import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ScrollView, TextInput, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { useMandals, useVillagesOf, type VillageSummary } from '../src/api/oorsabha';
import { AppText } from '../src/components/AppText';
import { Badge } from '../src/components/Badge';
import { Button } from '../src/components/Button';
import { Card } from '../src/components/Card';
import { CardGrid } from '../src/components/Layout';
import { LanguageSwitcher } from '../src/components/LanguageSwitcher';
import { EmptyState, PageHeader } from '../src/components/Sections';
import { inputStyle } from '../src/components/SignInPanel';
import { useVillageContext } from '../src/state/VillageContext';
import { ApiError } from '../src/api/http';
import { VillageStatus } from '../src/components/VillageStatus';
import { contentMaxWidth, useBreakpoint } from '../src/theme/breakpoints';
import { colors, spacing } from '../src/theme/tokens';

function nameOf(place: { displayName: string }): string {
  return place.displayName;
}

/**
 * Village choice from the published LGD reference: first the mandal, then a revenue village in it. Repeated names
 * are told apart by their LGD code. The choice only sets what the app shows; it grants nothing.
 */
export default function VillageScreen() {
  const ctx = useVillageContext();
  if (ctx.error || ctx.loading) return <VillageStatus failed={ctx.error} retry={ctx.retry} />;
  return <Picker key={ctx.actor ?? 'guest'} />;
}
function Picker() {
  const { t } = useTranslation();
  const router = useRouter();
  const { mode } = useLocalSearchParams<{ mode?: string }>();
  const switching = mode === 'switch';
  const ctx = useVillageContext();
  const scroll = useRef<React.ComponentRef<typeof ScrollView>>(null);
  const busy = useRef(false);
  const mounted = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);
  const [saving, setSaving] = useState(false);
  const [failure, setFailure] = useState<'inactive' | 'saveError' | null>(null);
  const [attempt, setAttempt] = useState<VillageSummary | null>(null);
  const [browseMode, setBrowseMode] = useState(false);
  const bp = useBreakpoint();
  const insets = useSafeAreaInsets();
  const mandals = useMandals();
  const [mandalId, setMandalId] = useState<string | null>(null);
  const [filter, setFilter] = useState('');
  const villages = useVillagesOf(mandalId);
  const mandal = mandals.data?.find((m) => m.id === mandalId);

  const shown = useMemo(() => {
    const q = filter.trim().toLowerCase();
    const all = villages.data ?? [];
    return q
      ? all.filter(
          (v) =>
            v.displayName.toLowerCase().includes(q) || v.officialName.toLowerCase().includes(q),
        )
      : all;
  }, [villages.data, filter]);

  // Two villages with the same name in a mandal are distinguished by their official code.
  const repeated = useMemo(() => {
    const counts = new Map<string, number>();
    for (const v of villages.data ?? [])
      counts.set(v.officialName, (counts.get(v.officialName) ?? 0) + 1);
    return counts;
  }, [villages.data]);

  const browse = (id: string) => {
    if (ctx.browse(id)) router.replace('/home');
  };
  const choose = async (village: VillageSummary) => {
    if (busy.current) return;
    if (!ctx.actor || browseMode) {
      browse(village.id);
      return;
    }
    busy.current = true;
    scroll.current?.scrollTo({ y: 0, animated: false });
    setSaving(true);
    setAttempt(village);
    setFailure(null);
    try {
      if ((await ctx.select(village.id)) && mounted.current) router.replace('/home');
    } catch (err) {
      if (mounted.current)
        setFailure(err instanceof ApiError && err.status === 404 ? 'inactive' : 'saveError');
      if (err instanceof ApiError && (err.status === 401 || err.status === 403)) await ctx.retry();
    } finally {
      busy.current = false;
      if (mounted.current) setSaving(false);
    }
  };
  return (
    <ScrollView
      ref={scroll}
      style={{ flex: 1, backgroundColor: colors.background }}
      contentContainerStyle={{ flexGrow: 1, paddingTop: insets.top, paddingBottom: insets.bottom }}
    >
      <View
        style={{
          width: '100%',
          maxWidth: contentMaxWidth(bp),
          alignSelf: 'center',
          padding: bp === 'compact' ? spacing.lg : spacing.xl,
          gap: spacing.xl,
        }}
      >
        <PageHeader title={t(switching ? 'village.titleSwitch' : 'village.title')} />
        <AppText color={colors.textSecondary}>
          {t(ctx.actor && !browseMode ? 'village.residentChoice' : 'village.browseNote')}
        </AppText>

        {ctx.actor && (
          <Button
            variant="secondary"
            disabled={saving}
            label={t(browseMode ? 'village.title' : 'village.browse')}
            onPress={() => {
              setBrowseMode(!browseMode);
              setFailure(null);
            }}
          />
        )}
        {saving && <AppText accessibilityLiveRegion="polite">{t('village.saving')}</AppText>}
        {failure && attempt && (
          <Card>
            <AppText accessibilityLiveRegion="polite">
              {t(`village.${failure}`, { name: attempt.displayName })}
            </AppText>
            {failure === 'inactive' ? (
              <Button label={t('village.browse')} onPress={() => browse(attempt.id)} />
            ) : (
              <Button label={t('common.retry')} onPress={() => void choose(attempt)} />
            )}
          </Card>
        )}
        {mandalId === null ? (
          <View style={{ gap: spacing.md }}>
            <AppText variant="heading" accessibilityRole="header">
              {t('village.chooseMandal')}
            </AppText>
            {mandals.isPending && !mandals.isPaused ? (
              <AppText accessibilityLiveRegion="polite">{t('common.loading')}</AppText>
            ) : mandals.isError || mandals.isPaused ? (
              <Card>
                <AppText>{t('village.loadError')}</AppText>
                <Button
                  label={t('common.retry')}
                  variant="secondary"
                  onPress={() => void mandals.refetch()}
                />
              </Card>
            ) : mandals.data?.length === 0 ? (
              <EmptyState icon="search-outline" message={t('village.noMatch')} />
            ) : (
              <CardGrid>
                {(mandals.data ?? []).map((m) => (
                  <Card
                    key={m.id}
                    onPress={() => setMandalId(m.id)}
                    label={`${nameOf(m)}, ${t('village.mandalOf', { district: nameOf(m.district) })}`}
                  >
                    <AppText variant="title" lang={m.nameLanguage === 'te' ? 'te' : 'en'}>
                      {nameOf(m)}
                    </AppText>
                    <AppText variant="label" color={colors.textSecondary}>
                      {t('village.mandalOf', { district: nameOf(m.district) })}
                    </AppText>
                  </Card>
                ))}
              </CardGrid>
            )}
          </View>
        ) : (
          <View style={{ gap: spacing.md }}>
            <AppText variant="heading" accessibilityRole="header">
              {t('village.chooseVillage', { mandal: mandal ? nameOf(mandal) : '' })}
            </AppText>
            <Button
              disabled={saving}
              label={t('village.changeMandal')}
              variant="secondary"
              icon="arrow-back"
              onPress={() => {
                setMandalId(null);
                setFilter('');
                setFailure(null);
              }}
            />
            <TextInput
              value={filter}
              onChangeText={setFilter}
              accessibilityLabel={t('village.filter')}
              placeholder={t('village.filter')}
              placeholderTextColor={colors.textSecondary}
              style={inputStyle}
            />
            {villages.isPending && !villages.isPaused ? (
              <AppText accessibilityLiveRegion="polite">{t('common.loading')}</AppText>
            ) : villages.isError || villages.isPaused ? (
              <Card>
                <AppText>{t('village.loadError')}</AppText>
                <Button
                  label={t('common.retry')}
                  variant="secondary"
                  onPress={() => void villages.refetch()}
                />
              </Card>
            ) : shown.length === 0 ? (
              <EmptyState icon="search-outline" message={t('village.noMatch')} />
            ) : (
              <CardGrid>
                {shown.map((v) => {
                  const selected = switching && ctx.villageId === v.id;
                  const label =
                    (repeated.get(v.officialName) ?? 0) > 1
                      ? `${v.displayName} (LGD ${v.officialCode})`
                      : v.displayName;
                  return (
                    <Card
                      key={v.id}
                      onPress={saving ? undefined : () => void choose(v)}
                      label={t('village.select', { name: label })}
                      stripe={selected ? colors.primary : undefined}
                    >
                      {selected ? (
                        <Badge
                          label={t('village.selected')}
                          tone="success"
                          icon="checkmark-circle"
                        />
                      ) : null}
                      <AppText variant="heading" lang={v.nameLanguage === 'te' ? 'te' : 'en'}>
                        {label}
                      </AppText>
                      <AppText variant="caption" color={colors.textSecondary}>
                        {v.subdistrict.displayName} · {v.district.displayName}
                      </AppText>
                    </Card>
                  );
                })}
              </CardGrid>
            )}
          </View>
        )}

        <AppText variant="caption" color={colors.textSecondary}>
          {t('village.contextNote')}
        </AppText>
        {!switching ? <LanguageSwitcher /> : null}
        {switching ? (
          <Button
            label={t('village.cancel')}
            variant="secondary"
            onPress={() => (router.canGoBack() ? router.back() : router.replace('/home'))}
          />
        ) : null}
      </View>
    </ScrollView>
  );
}
