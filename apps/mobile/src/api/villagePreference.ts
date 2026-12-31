import type { components } from '@villora/api-client';
import { ApiError, get, request, sessionWriteHeaders } from './http';
import type { Me } from './account';

type Preference = components['schemas']['SelectedVillage'];
const path = '/api/v1/me/village';
export const preferenceKey = (actor: string | undefined) => ['session', 'village', actor] as const;
export const readPreference = () => get<Preference>(path, { auth: true });

/** Capture credentials before checking the actor. Never refresh/replay a choice under a new session. */
export async function savePreference(actor: string, villageId: string): Promise<Preference> {
  const headers = await sessionWriteHeaders();
  if (!headers || (await get<Me>('/api/v1/me', { boundHeaders: headers })).id !== actor)
    throw new ApiError(401, { code: 'session_changed' });
  const body: components['schemas']['SelectVillageRequest'] = { villageId };
  const result = await request<Preference>('PUT', path, { body, boundHeaders: headers });
  if (!result.ok) throw new ApiError(result.status, result.problem);
  if (result.data?.villageId !== villageId) throw new Error('unexpected_preference');
  return result.data;
}
