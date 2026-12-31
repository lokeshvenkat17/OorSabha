import { useQuery, useQueryClient } from '@tanstack/react-query';
import { createContext, useContext, type ReactNode } from 'react';
import { fetchMe, meKey, type Me } from '../api/account';
import { preferenceKey, readPreference, savePreference } from '../api/villagePreference';
import { useDemo } from './DemoStateProvider';

function useVillageState() {
  const client = useQueryClient();
  const { state, ready, actions } = useDemo();
  const me = useQuery({ queryKey: meKey, queryFn: fetchMe, retry: false });
  const actor = me.data?.id;
  const key = preferenceKey(actor);
  const preference = useQuery({
    queryKey: key,
    queryFn: readPreference,
    enabled: !!actor,
    retry: false,
  });
  // Temporary signed-in browse context, never a preference and never written to device storage.
  const browseKey = ['session', 'browse', actor];
  const browsing = useQuery<string | null>({
    queryKey: browseKey,
    queryFn: () => null,
    enabled: false,
  });
  const error =
    me.isError || me.isPaused || (!!actor && (preference.isError || preference.isPaused));
  const loading = !ready || me.isPending || (!!actor && preference.isPending);
  const villageId =
    error || loading
      ? null
      : actor
        ? (browsing.data ?? preference.data?.villageId ?? null)
        : state.villageId;
  const current = () => {
    const account = client.getQueryData<Me | null>(meKey);
    return (
      account !== undefined && account?.id === actor && account?.signedInAt === me.data?.signedInAt
    );
  };
  return {
    actor,
    signedInAt: me.data?.signedInAt,
    villageId,
    error,
    loading,
    browseOnly: !actor || !!browsing.data,
    retry: async () => {
      await me.refetch();
      if (actor && current()) await preference.refetch();
    },
    browse: (id: string) => {
      if (!current() || error || loading) return false;
      if (actor) client.setQueryData(browseKey, id);
      else actions.completeOnboarding(id);
      return true;
    },
    select: async (id: string) => {
      if (!actor || !current() || error || loading) return false;
      await client.cancelQueries({ queryKey: key });
      const confirmed = await savePreference(actor, id);
      if (!current()) return false;
      client.setQueryData(key, confirmed);
      client.setQueryData(browseKey, null);
      return true;
    },
  };
}
const VillageContext = createContext<ReturnType<typeof useVillageState> | null>(null);
export function VillageProvider({ children }: { children: ReactNode }) {
  const value = useVillageState();
  return <VillageContext.Provider value={value}>{children}</VillageContext.Provider>;
}
export function useVillageContext() {
  const value = useContext(VillageContext);
  if (!value) throw new Error('Missing VillageProvider');
  return value;
}
