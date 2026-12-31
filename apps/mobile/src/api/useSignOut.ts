import { useMutation, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { meKey, signOut } from './account';

export async function clearSessionCache(client: QueryClient) {
  await client.cancelQueries({ queryKey: ['session'] });
  client.removeQueries({ predicate: (q) => q.queryKey[0] === 'session' && q.queryKey[1] !== 'me' });
  client.getMutationCache().clear();
  client.setQueryData(meKey, null);
}
export function useSignOut() {
  const client = useQueryClient();
  return useMutation({
    networkMode: 'always',
    mutationFn: signOut,
    onSuccess: () => clearSessionCache(client),
  });
}
