'use client';

import { QueryClient, QueryClientProvider, useQuery } from '@tanstack/react-query';
import { createOorSabhaClient } from '@villora/api-client';
import { useState } from 'react';

// The static page is public. Only inspect the caller's own session; never infer a staff assignment from it.
async function checkResidentSession({ signal }: { signal: AbortSignal }) {
  const api = createOorSabhaClient({
    baseUrl: window.location.origin,
    credentials: 'same-origin',
    cache: 'no-store',
  });
  const { data, response } = await api.GET('/api/v1/me', {
    signal: AbortSignal.any([signal, AbortSignal.timeout(15000)]),
  });
  if (response.status === 401) return 'no-access-session';
  if (!data) throw new Error('session_unavailable');
  return 'resident-session';
}

function SessionStatus() {
  const status = useQuery({
    queryKey: ['operations', 'own-session-status'],
    queryFn: checkResidentSession,
    retry: false,
    gcTime: 0,
  });
  return (
    <section aria-labelledby="session-heading">
      <h2 id="session-heading">Access check</h2>
      <p role="status" aria-live="polite">
        {status.isPaused
          ? 'Offline. Reconnect and check again.'
          : status.isFetching
            ? 'Checking this browser’s session…'
            : status.isError
              ? 'The API did not respond. Wait for the preview to wake, then try again.'
              : status.data === 'resident-session'
                ? 'Resident session confirmed. This does not grant administrative access.'
                : 'No current resident access session was confirmed.'}
      </p>
      <button
        type="button"
        style={{ minHeight: 44, paddingInline: 16 }}
        disabled={status.isFetching}
        onClick={() => void status.refetch()}
      >
        Check again
      </button>
    </section>
  );
}

export default function OperationsEntry() {
  const [client] = useState(() => new QueryClient());
  return (
    <main style={{ padding: 24, maxWidth: 640, margin: '0 auto' }}>
      <p>Closed preview</p>
      <h1>OorSabha operations</h1>
      <QueryClientProvider client={client}>
        <SessionStatus />
      </QueryClientProvider>
      <p>
        Staff enrollment and assignment management are not enabled. This page cannot grant roles or
        read private village or business records.
      </p>
      {/* Full navigation is required: the resident app is a separate Expo export outside the Next basePath. */}
      {/* eslint-disable-next-line @next/next/no-html-link-for-pages */}
      <a href="/">Return to the resident app</a>
    </main>
  );
}
