import { Redirect } from 'expo-router';
import { useVillageContext } from '../src/state/VillageContext';
import { VillageStatus } from '../src/components/VillageStatus';
export default function Index() {
  const { error, loading, actor, villageId, retry } = useVillageContext();
  if (loading || error) return <VillageStatus failed={error} retry={retry} />;
  return <Redirect href={villageId ? '/home' : actor ? '/village' : '/welcome'} />;
}
