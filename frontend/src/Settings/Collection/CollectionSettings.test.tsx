import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, renderHook, screen } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  setAddPlatformOption,
  useAddPlatformOptions,
} from 'AddPlatform/addPlatformOptionsStore';
import CollectionSettings from './CollectionSettings';

const mockUpdateSetting = vi.fn();
const mockSaveMediaManagementSettings = vi.fn();

let mockCollectionPreferencesJson = '';

vi.mock('Utilities/String/translate', () => ({
  default: (key: string) => key,
}));

vi.mock('Components/Page/PageContentBody', () => ({
  default: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
}));

vi.mock('Settings/SettingsPage', () => ({
  default: ({
    children,
    onSavePress,
  }: {
    children: React.ReactNode;
    onSavePress: () => void;
  }) => (
    <div>
      <button type="button" onClick={onSavePress}>
        Save
      </button>
      {children}
    </div>
  ),
}));

vi.mock('Settings/Collection/RegionOrderingSection', () => ({
  default: () => <div data-testid="region-ordering" />,
}));

vi.mock('Settings/MediaManagement/useMediaManagementSettings', () => ({
  useManageMediaManagementSettings: () => ({
    settings: {
      hiddenRegions: { value: '' },
      collectionPreferencesJson: { value: mockCollectionPreferencesJson },
      autoDownloadRequiredBios: { value: false },
    },
    hasPendingChanges: false,
    isSaving: false,
    saveSettings: mockSaveMediaManagementSettings,
    updateSetting: mockUpdateSetting,
  }),
}));

function renderCollectionSettings() {
  const queryClient = new QueryClient();

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <CollectionSettings />
      </MemoryRouter>
    </QueryClientProvider>
  );
}

describe('CollectionSettings', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockCollectionPreferencesJson = '';
    setAddPlatformOption('encryptionPreference', 'notEncrypted');
    setAddPlatformOption('preferEncryptedRoms', false);
  });

  it('exposes encryptionPreference selector, syncs preferEncryptedRoms, and persists both on Save', () => {
    renderCollectionSettings();

    const select = screen.getByDisplayValue(
      'Decrypted (Recommended for Emulators)'
    ) as HTMLSelectElement;
    expect(select).toBeInTheDocument();

    fireEvent.change(select, { target: { value: 'encrypted' } });

    const { result } = renderHook(() => useAddPlatformOptions());
    expect(result.current.encryptionPreference).toBe('encrypted');
    expect(result.current.preferEncryptedRoms).toBe(true);

    fireEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(mockUpdateSetting).toHaveBeenCalledWith(
      'collectionPreferencesJson',
      expect.any(String)
    );
    const savedJson = mockUpdateSetting.mock.calls.find(
      (call) => call[0] === 'collectionPreferencesJson'
    )?.[1];
    const parsed = JSON.parse(savedJson);
    expect(parsed.encryptionPreference).toBe('encrypted');
    expect(parsed.preferEncryptedRoms).toBe(true);
    expect(mockSaveMediaManagementSettings).toHaveBeenCalledTimes(1);
  });

  it('hydrates encryptionPreference and preferEncryptedRoms from collectionPreferencesJson', () => {
    mockCollectionPreferencesJson = JSON.stringify({
      encryptionPreference: 'both',
      preferEncryptedRoms: false,
    });

    renderCollectionSettings();

    expect(screen.getByDisplayValue('Both')).toBeInTheDocument();
    const { result } = renderHook(() => useAddPlatformOptions());
    expect(result.current.encryptionPreference).toBe('both');
    expect(result.current.preferEncryptedRoms).toBe(false);
  });
});
