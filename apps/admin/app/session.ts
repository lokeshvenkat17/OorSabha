import { createOorSabhaClient } from '@villora/api-client';

export function sessionClient() {
  if (window.location.protocol !== 'https:') throw new Error('secure_connection_required');
  return createOorSabhaClient({
    baseUrl: window.location.origin,
    mode: 'same-origin',
    credentials: 'same-origin',
    cache: 'no-store',
    redirect: 'error',
  });
}

export async function checkAccess({ signal }: { signal: AbortSignal }) {
  const api = sessionClient();
  const options = { signal: AbortSignal.any([signal, AbortSignal.timeout(15000)]) };
  const staff = await api.GET('/api/v1/admin/me', options);
  if (
    staff.response.ok &&
    (staff.data?.role === 'PlatformAdmin' || staff.data?.role === 'VillageAdmin') &&
    staff.data.name
  ) {
    return { kind: 'staff', name: staff.data.name, role: staff.data.role } as const;
  }
  if (staff.response.status !== 401) throw new Error('access_unconfirmed');
  const resident = await api.GET('/api/v1/me', options);
  if (resident.response.status === 401) return { kind: 'signedOut' } as const;
  if (resident.response.ok && resident.data) return { kind: 'resident' } as const;
  throw new Error('access_unconfirmed');
}

export async function staffPostOptions(api: ReturnType<typeof sessionClient>) {
  const { data } = await api.GET('/api/v1/auth/csrf', { signal: AbortSignal.timeout(15000) });
  if (!data?.csrfToken) throw new Error('csrf_unavailable');
  return {
    headers: { 'X-CSRF-Token': data.csrfToken, 'X-Staff-Request': '1' },
    signal: AbortSignal.timeout(15000),
  };
}
