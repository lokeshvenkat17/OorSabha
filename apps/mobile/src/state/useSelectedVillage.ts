import { useVillage, type VillageDetail } from '../api/oorsabha';
import type { Village } from '../data/types';
import type { LocalizedText } from '../i18n/localized';
import { useLang } from '../i18n/useLang';
import { useVillageContext } from './VillageContext';

type Named = { officialName: string; displayName: string; nameLanguage: string };

/** The official English name, plus the name in the UI language when the API has one (never invented). */
function named(place: Named, lang: string): LocalizedText {
  return place.nameLanguage === lang && lang !== 'en'
    ? { en: place.officialName, [lang]: place.displayName }
    : { en: place.officialName };
}

export function toVillage(detail: VillageDetail, lang: string): Village {
  return {
    id: detail.id,
    name: named(detail, lang),
    subdistrict: named(detail.subdistrict, lang),
    district: named(detail.district, lang),
    state: named(detail.state, lang),
    description: {},
  };
}

/**
 * The village the user chose to look at, loaded from the geography API. This is a display preference only and
 * grants nothing (the selected village is never authority).
 */
export function useSelectedVillage(): Village | undefined {
  const { villageId } = useVillageContext();
  const lang = useLang();
  const query = useVillage(villageId);
  return query.data ? toVillage(query.data, lang) : undefined;
}
