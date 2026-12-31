import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import SetupWizardModalContent from './SetupWizardModalContent';

const mockNavigate = vi.fn();
const mockSaveGeneralSettings = vi.fn();
const mockSaveUiSettings = vi.fn();
const mockSaveIaIndexer = vi.fn();
const mockSaveMetadataSources = vi.fn();
const mockAddRootFolder = vi.fn();

let mockAuthMethodValue = 'forms';
let mockServerAuth = 'forms';

vi.mock('react-router-dom', async () => {
  const actual = await vi.importActual<typeof import('react-router-dom')>(
    'react-router-dom'
  );

  return {
    ...actual,
    useNavigate: () => mockNavigate,
  };
});

vi.mock('Utilities/String/translate', () => ({
  default: (key: string, tokens?: Record<string, string | number | boolean>) =>
    tokens ? `${key}:${JSON.stringify(tokens)}` : key,
}));

vi.mock('System/Status/useSystemStatus', () => ({
  default: () => ({
    data: { authentication: mockServerAuth },
    refetch: vi.fn(),
  }),
  useSystemStatusData: () => ({ authentication: mockServerAuth }),
}));

vi.mock('Settings/General/useGeneralSettings', () => ({
  useManageGeneralSettings: () => ({
    settings: {
      authenticationMethod: {
        value: mockAuthMethodValue,
        errors: [],
        warnings: [],
      },
      authenticationRequired: { value: 'enabled', errors: [], warnings: [] },
      username: { value: 'admin', errors: [], warnings: [] },
      password: { value: '', errors: [], warnings: [] },
      passwordConfirmation: { value: '', errors: [], warnings: [] },
      allowedHosts: { value: '*', errors: [], warnings: [] },
      oidcAuthority: { value: '', errors: [], warnings: [] },
      oidcClientId: { value: '', errors: [], warnings: [] },
      oidcClientSecret: { value: '', errors: [], warnings: [] },
      oidcUserIdentifier: { value: '', errors: [], warnings: [] },
      oidcScopes: { value: '', errors: [], warnings: [] },
    },
    isFetched: true,
    error: null,
    isSaving: false,
    saveError: null,
    hasPendingChanges: false,
    saveSettings: mockSaveGeneralSettings,
    saveSettingsAsync: vi.fn().mockResolvedValue({}),
    updateSetting: vi.fn(),
  }),
}));

vi.mock('Settings/MediaManagement/Naming/useNamingSettings', () => ({
  useManageNamingSettings: () => ({
    settings: {
      renameGames: { value: true, errors: [], warnings: [] },
    },
    hasPendingChanges: false,
    isSaving: false,
    saveSettings: vi.fn(),
    updateSetting: vi.fn(),
  }),
}));

vi.mock('Settings/Indexers/useIndexers', () => ({
  useIndexers: () => ({ data: [] }),
  useIndexerSchema: () => ({ schema: [] }),
}));

vi.mock('Settings/useProviderSettings', () => ({
  useSaveProviderSettings: () => ({
    save: mockSaveIaIndexer,
    isSaving: false,
  }),
}));

vi.mock('Helpers/Hooks/useApiQuery', () => ({
  default: () => ({
    data: undefined,
    isFetching: false,
    isFetched: true,
    error: null,
  }),
}));

vi.mock('RootFolder/useRootFolders', () => ({
  default: () => ({
    data: [
      {
        id: 1,
        path: '/roms',
        accessible: true,
        isEmpty: false,
        freeSpace: 1024 * 1024 * 1024,
        unmappedFolders: [],
      },
    ],
  }),
  useAddRootFolder: () => ({
    addRootFolder: mockAddRootFolder,
    addRootFolderAsync: vi.fn().mockResolvedValue({}),
    isAdding: false,
    addError: null,
  }),
}));

vi.mock('Components/Form/PathInput', () => ({
  default: function MockPathInput({
    name,
    value,
    placeholder,
    onChange,
  }: {
    name: string;
    value?: string;
    placeholder?: string;
    onChange: (change: { name: string; value: string }) => void;
  }) {
    const handleChange = React.useCallback(
      (e: React.ChangeEvent<HTMLInputElement>) => {
        onChange({ name, value: e.target.value });
      },
      [name, onChange]
    );

    return (
      <input
        aria-label={name}
        value={value ?? ''}
        placeholder={placeholder}
        onChange={handleChange}
      />
    );
  },
}));

vi.mock('Settings/Indexers/useIndexers', () => ({
  useIndexers: () => ({
    data: [
      {
        id: 10,
        name: 'Internet Archive',
        implementation: 'InternetArchiveIndexer',
        implementationName: 'Internet Archive',
        configContract: 'InternetArchiveIndexerSettings',
        infoLink: '',
        message: { message: '', type: 'info' },
        supportsRss: false,
        supportsSearch: true,
        enableRss: false,
        enableAutomaticSearch: true,
        enableInteractiveSearch: true,
        protocol: 'internetArchive',
        priority: 25,
        downloadClientId: 0,
        tags: [],
        fields: [
          { name: 's3AccessKey', value: '' },
          { name: 's3SecretKey', value: '' },
          { name: 'primaryArchiveUrls', value: [] },
        ],
      },
    ],
  }),
  useIndexerSchema: () => ({ schema: [] }),
  useTestIndexer: () => ({
    testIndexer: vi.fn(),
    isTesting: false,
    testError: null,
  }),
}));

vi.mock('Settings/useProviderSettings', () => ({
  useSaveProviderSettings: () => ({
    save: mockSaveIaIndexer,
    isSaving: false,
    saveError: null,
  }),
}));

vi.mock('Settings/UI/useUiSettings', () => ({
  useSaveUiSettings: () => mockSaveUiSettings,
  useUiSettingsValues: () => ({ consoleRegion: 'US' }),
}));

vi.mock('Helpers/Hooks/useApiQuery', () => ({
  default: () => ({
    data: {
      enableNoIntroLibretro: true,
      enableHtgdbSmdb: true,
      enableLaunchBox: true,
      enableScreenScraper: false,
      screenScraperUsername: '',
      screenScraperPassword: '',
      enableIgdb: false,
      igdbClientId: '',
      igdbClientSecret: '',
      enableTheGamesDb: false,
      theGamesDbApiKey: '',
    },
  }),
}));

vi.mock('Helpers/Hooks/useApiMutation', () => ({
  default: () => ({
    mutate: mockSaveMetadataSources,
    isPending: false,
    error: null,
  }),
}));

describe('SetupWizardModalContent', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockAuthMethodValue = 'forms';
    mockServerAuth = 'forms';
  });

  it('disables Next on Step 1 when authenticationMethod is none', () => {
    mockAuthMethodValue = 'none';
    mockServerAuth = 'none';

    render(
      <MemoryRouter>
        <SetupWizardModalContent isFirstRun={true} onModalClose={vi.fn()} />
      </MemoryRouter>
    );

    expect(
      screen.getByText(
        /Controllarr Setup Wizard — Step 1 of 7: Security & Access/i
      )
    ).toBeInTheDocument();
    const nextButton = screen.getByRole('button', { name: /SaveAndNext/i });
    expect(nextButton).toBeDisabled();
  });

  it('walks through all 7 steps and persists setupWizardCompleted', () => {
    const onModalClose = vi.fn();

    render(
      <MemoryRouter>
        <SetupWizardModalContent
          isFirstRun={false}
          onModalClose={onModalClose}
        />
      </MemoryRouter>
    );

    // Step 1 -> Step 2
    fireEvent.click(screen.getByRole('button', { name: /^Next$/i }));
    expect(
      screen.getByText(
        /Controllarr Setup Wizard — Step 2 of 7: Library & Renaming/i
      )
    ).toBeInTheDocument();
    expect(
      screen.getByText(/SetupWizardFreeSpace.*"freeSpace":"1 GiB"/)
    ).toBeInTheDocument();

    // Step 2 -> Step 3 (Internet Archive Keys)
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(
        /Controllarr Setup Wizard — Step 3 of 7: Internet Archive Keys/i
      )
    ).toBeInTheDocument();

    // Step 3 -> Step 4 (Preferred Archives)
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(
        /Controllarr Setup Wizard — Step 4 of 7: Preferred Archives/i
      )
    ).toBeInTheDocument();

    // Step 4 -> Step 5 (Metadata Scrapers)
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(
        /Controllarr Setup Wizard — Step 5 of 7: Metadata Scrapers/i
      )
    ).toBeInTheDocument();

    // Step 5 -> Step 6 (Import Library)
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(
        /Controllarr Setup Wizard — Step 6 of 7: Import Library/i
      )
    ).toBeInTheDocument();
    expect(screen.getByLabelText('importFolderPath')).toBeInTheDocument();

    // Step 6 -> Step 7 (Summary)
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(/Controllarr Setup Wizard — Step 7 of 7: Summary/i)
    ).toBeInTheDocument();

    // Finish & Add Your First Platform
    fireEvent.click(
      screen.getByRole('button', { name: /SetupWizardFinishAddPlatform/i })
    );
    expect(mockSaveUiSettings).toHaveBeenCalledWith({
      setupWizardCompleted: true,
    });
    expect(onModalClose).toHaveBeenCalledTimes(1);
    expect(mockNavigate).toHaveBeenCalledWith('/add/new');
  });

  it('persists consoleRegion on Step 2 and supports jumping to indexers on Step 7', () => {
    const onModalClose = vi.fn();

    render(
      <MemoryRouter>
        <SetupWizardModalContent
          isFirstRun={false}
          onModalClose={onModalClose}
        />
      </MemoryRouter>
    );

    // Step 1 -> Step 2
    fireEvent.click(screen.getByRole('button', { name: /^Next$/i }));

    // Change Console Region Naming to JP
    const regionButton = screen.getByRole('button', {
      name: /North America \/ USA/i,
    });
    fireEvent.click(regionButton);
    fireEvent.click(
      screen.getByText(/Japan \/ NTSC-J \(Famicom, Mega Drive, PC Engine\)/i)
    );
    expect(mockSaveUiSettings).toHaveBeenCalledWith({ consoleRegion: 'JP' });

    // Skip to Step 7 (Summary)
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));

    // Quick-action shortcut to Indexers / Prowlarr Sync
    fireEvent.click(
      screen.getByRole('button', {
        name: /Configure Indexers \/ Prowlarr Sync/i,
      })
    );
    expect(mockSaveUiSettings).toHaveBeenCalledWith({
      setupWizardCompleted: true,
    });
    expect(onModalClose).toHaveBeenCalledTimes(1);
    expect(mockNavigate).toHaveBeenCalledWith('/settings/indexers');
  });
});
