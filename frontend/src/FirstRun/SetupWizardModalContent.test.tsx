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
  default: (key: string) => key,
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
      authenticationMethod: { value: mockAuthMethodValue, errors: [], warnings: [] },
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
    updateSetting: vi.fn(),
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
    isAdding: false,
    addError: null,
  }),
}));

vi.mock('Components/Form/PathInput', () => ({
  default: ({
    name,
    value,
    placeholder,
    onChange,
  }: {
    name: string;
    value?: string;
    placeholder?: string;
    onChange: (change: { name: string; value: string }) => void;
  }) => (
    <input
      aria-label={name}
      value={value ?? ''}
      placeholder={placeholder}
      onChange={(e) => onChange({ name, value: e.target.value })}
    />
  ),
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
        seasonSearchMaximumSingleGameAge: 0,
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

    expect(screen.getByText(/Step 1 of 6: Security & Access/)).toBeInTheDocument();
    const nextButton = screen.getByRole('button', { name: /Save & Next/i });
    expect(nextButton).toBeDisabled();
  });

  it('walks through all 6 steps without RetroAchievements and persists setupWizardCompleted', () => {
    const onModalClose = vi.fn();

    render(
      <MemoryRouter>
        <SetupWizardModalContent isFirstRun={false} onModalClose={onModalClose} />
      </MemoryRouter>
    );

    // Step 1 -> Step 2
    fireEvent.click(screen.getByRole('button', { name: /^Next$/i }));
    expect(screen.getByText(/Step 2 of 6: Base Library Path/)).toBeInTheDocument();
    expect(screen.getByText('1 GiB free')).toBeInTheDocument();

    // Step 2 -> Step 3
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(/Step 3 of 6: Internet Archive Keys/)
    ).toBeInTheDocument();
    expect(
      screen.getByRole('link', { name: /Internet Archive S3 Keys page/i })
    ).toHaveAttribute('href', 'https://archive.org/account/s3.php');
    expect(screen.getByText(/not required/i)).toBeInTheDocument();

    // Step 3 -> Step 4
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(/Step 4 of 6: Preferred Archives/)
    ).toBeInTheDocument();
    expect(
      screen.getByPlaceholderText(
        'https://archive.org/details/example-console-collection'
      )
    ).toBeInTheDocument();
    expect(
      screen.getByText(/Settings → Indexers → Internet Archive/i)
    ).toBeInTheDocument();

    // Step 4 -> Step 5
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(
      screen.getByText(/Step 5 of 6: Metadata Scrapers/)
    ).toBeInTheDocument();
    expect(screen.getByText('ScreenScraper')).toBeInTheDocument();
    expect(screen.getByText('IGDB')).toBeInTheDocument();
    expect(screen.getByText('TheGamesDB')).toBeInTheDocument();
    expect(screen.queryByText(/RetroAchievements/i)).not.toBeInTheDocument();

    // Step 5 -> Step 6
    fireEvent.click(screen.getByRole('button', { name: /Skip/i }));
    expect(screen.getByText(/Step 6 of 6: Summary/)).toBeInTheDocument();
    expect(screen.getByText(/Mega/i)).toBeInTheDocument();

    // Finish & Add Your First Platform
    fireEvent.click(
      screen.getByRole('button', { name: /Finish & Add Your First Platform/i })
    );
    expect(mockSaveUiSettings).toHaveBeenCalledWith({
      setupWizardCompleted: true,
    });
    expect(onModalClose).toHaveBeenCalledTimes(1);
    expect(mockNavigate).toHaveBeenCalledWith('/add/new');
  });
});
