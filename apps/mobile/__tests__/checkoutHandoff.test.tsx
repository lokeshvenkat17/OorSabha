import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import ShopScreen from '../app/(tabs)/shop/[sellerId]';
import { placeOrder } from '../src/api/oorsabha';
import '../src/i18n';

const mockVillage = {
  actor: undefined as string | undefined,
  signedInAt: undefined as string | undefined,
  villageId: 'guest-delivery' as string | null,
  loading: false,
};
jest.mock('../src/state/VillageContext', () => ({ useVillageContext: () => mockVillage }));
jest.mock('expo-router', () => ({
  useLocalSearchParams: () => ({ sellerId: 'shop' }),
  usePathname: () => '/shop/shop',
  useRouter: () => ({}),
}));
jest.mock('../src/api/oorsabha', () => ({
  newIdempotencyKey: () => 'test-key',
  rupees: (p: number) => `₹${p / 100}`,
  useProducts: () => ({
    data: [{ id: 'rice', name: 'Rice', unit: 'kg', category: 'groceries', pricePaise: 6500 }],
  }),
  placeOrder: jest.fn(),
}));
jest.mock('../src/components/SignInPanel', () => ({
  SignInPanel: ({
    onSignedIn,
  }: {
    onSignedIn: (me: { id: string; signedInAt: string }) => void;
  }) => {
    const { Button } = jest.requireActual('react-native');
    return (
      <Button
        title="Finish checkout sign-in"
        onPress={() => onSignedIn({ id: 'first', signedInAt: 'session-one' })}
      />
    );
  },
}));
it('carries guest quantities and delivery village through checkout login only; account changes clear the form and cart', async () => {
  const client = new QueryClient({
    defaultOptions: { queries: { gcTime: Infinity }, mutations: { gcTime: Infinity } },
  });
  const ui = () => (
    <QueryClientProvider client={client}>
      <ShopScreen />
    </QueryClientProvider>
  );
  const view = await render(ui());
  await fireEvent.press(screen.getByLabelText('Add'));
  await fireEvent.press(screen.getByLabelText('Add one Rice'));
  await fireEvent.press(screen.getByLabelText('Review order'));
  await fireEvent.press(screen.getByText('Finish checkout sign-in'));
  Object.assign(mockVillage, {
    actor: 'first',
    signedInAt: 'session-one',
    villageId: null,
    loading: true,
  });
  await view.rerender(ui());
  await fireEvent.changeText(screen.getByLabelText('Delivery address'), 'Synthetic address');
  // A returning customer's preference, even if resolved during checkout, is not the delivery village.
  Object.assign(mockVillage, { villageId: 'saved-community', loading: false });
  await view.rerender(ui());
  jest.mocked(placeOrder).mockRejectedValueOnce(new Error('offline'));
  await fireEvent.press(screen.getByLabelText('Place order · ₹130'));
  await waitFor(() =>
    expect(placeOrder).toHaveBeenCalledWith(
      expect.objectContaining({
        villageId: 'guest-delivery',
        items: [{ productId: 'rice', quantity: 2 }],
        deliveryAddress: 'Synthetic address',
      }),
      'test-key',
    ),
  );
  Object.assign(mockVillage, { actor: 'other', signedInAt: 'session-two' });
  await view.rerender(ui());
  expect(screen.queryByLabelText('Review order')).toBeNull();
  await fireEvent.press(screen.getByLabelText('Add'));
  await fireEvent.press(screen.getByLabelText('Review order'));
  expect(screen.getByLabelText('Delivery address').props.value).toBe('');
  await view.unmount();
  client.clear();
});
