import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import ImportPlatform from './ImportPlatform';

const mockStartJobMutate = vi.fn();
const mockFetchJson = vi.fn();
let mockJobsData: unknown[] = [];

const mockImportFolders = [
  {
    id: 7,
    path: '/staging/roms',
    accessible: true,
    isEmpty: false,
    unmappedFolders: [],
  },
];

vi.mock('Utilities/String/translate', () => ({
  default: (key: string) => key,
}));

vi.mock('Components/Page/PageContent', () => ({
  default: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
}));

vi.mock('Components/Page/PageContentBody', () => ({
  default: ({ children }: { children: React.ReactNode }) => (
    <div>{children}</div>
  ),
}));

vi.mock('Components/Page/PageHeading', () => ({
  default: ({ title }: { title: string }) => <h1>{title}</h1>,
}));

vi.mock('System/Status/useSystemStatus', () => ({
  useIsWindows: () => false,
}));

vi.mock('./useImportFolders', () => ({
  default: () => ({
    isFetching: false,
    isFetched: true,
    error: null,
    data: mockImportFolders,
  }),
  useImportFolder: (_id: number, _timeout: boolean, enabled = true) => ({
    isFetching: false,
    isFetched: enabled,
    error: null,
    data: enabled ? mockImportFolders[0] : undefined,
  }),
}));

const mockRootFolders = [
  {
    id: 1,
    path: '/roms',
    accessible: true,
    isEmpty: false,
    unmappedFolders: [],
  },
];

vi.mock('RootFolder/useRootFolders', () => ({
  default: () => ({
    data: mockRootFolders,
  }),
  useRootFolder: (id: number, _timeout: boolean, enabled = true) => {
    const match = enabled
      ? mockRootFolders.find((r) => r.id === id)
      : undefined;

    return {
      isFetching: false,
      isFetched: enabled,
      error: enabled && !match ? { status: 404 } : null,
      data: match,
    };
  },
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

vi.mock('Helpers/Hooks/useApiQuery', () => ({
  default: ({ path }: { path: string }) => ({
    queryKey: [path],
    data: path === '/import/smart/jobs' ? mockJobsData : undefined,
    isFetching: false,
    isFetched: true,
    error: null,
  }),
}));

vi.mock('Helpers/Hooks/useApiMutation', () => ({
  default: ({ path }: { path: string }) => {
    if (path === '/import/smart/jobs') {
      return {
        mutate: mockStartJobMutate,
        isPending: false,
        error: null,
      };
    }

    return {
      mutate: vi.fn(),
      isPending: false,
      error: null,
    };
  },
}));

vi.mock('Utilities/Fetch/fetchJson', () => ({
  default: (...args: unknown[]) => mockFetchJson(...args),
}));

vi.mock('Utilities/Fetch/getQueryPath', () => ({
  default: (path: string) => `/api/v5${path}`,
}));

function renderWithClient(initialEntry: string, routePath: string) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  window.Controllarr = { apiKey: 'test-key' } as typeof window.Controllarr;

  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialEntry]}>
        <Routes>
          <Route path={routePath} element={<ImportPlatform />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>
  );
}

describe('ImportPlatform', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockJobsData = [];
    mockFetchJson.mockResolvedValue({});
  });

  it('asks for the base folder on /add/import without auto-starting and starts Scan & Import or Preview Only on click', () => {
    renderWithClient('/add/import', '/add/import');

    const input = screen.getByLabelText('scanFolderPath') as HTMLInputElement;
    const importButton = screen.getByRole('button', { name: /Scan & Import/i });
    const previewButton = screen.getByRole('button', { name: /Preview Only/i });

    expect(input.value).toBe('');
    expect(importButton).toBeDisabled();
    expect(previewButton).toBeDisabled();
    expect(mockStartJobMutate).not.toHaveBeenCalled();

    fireEvent.change(input, { target: { value: '/incoming/roms' } });
    expect(importButton).not.toBeDisabled();
    expect(previewButton).not.toBeDisabled();
    expect(mockStartJobMutate).not.toHaveBeenCalled();

    fireEvent.click(importButton);
    expect(mockStartJobMutate).toHaveBeenCalledWith({
      folderPath: '/incoming/roms',
      rootFolderPath: '/roms',
      mode: 'Move',
      autoAddMissingPlatforms: true,
      dryRun: false,
    });

    fireEvent.click(previewButton);
    expect(mockStartJobMutate).toHaveBeenCalledWith({
      folderPath: '/incoming/roms',
      rootFolderPath: '/roms',
      mode: 'Move',
      autoAddMissingPlatforms: true,
      dryRun: true,
    });
  });

  it('pre-fills root folder on /add/import/:rootFolderId without 404 error', () => {
    renderWithClient('/add/import/1', '/add/import/:rootFolderId');

    const input = screen.getByLabelText('scanFolderPath') as HTMLInputElement;
    expect(input.value).toBe('/roms');
    expect(mockStartJobMutate).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: /Scan & Import/i }));
    expect(mockStartJobMutate).toHaveBeenCalledWith({
      folderPath: '/roms',
      rootFolderPath: '/roms',
      mode: 'Move',
      autoAddMissingPlatforms: true,
      dryRun: false,
    });
  });

  it('pre-fills saved folder on /add/import/:rootFolderId without auto-scanning on mount', () => {
    renderWithClient('/add/import/7', '/add/import/:rootFolderId');

    const input = screen.getByLabelText('scanFolderPath') as HTMLInputElement;
    expect(input.value).toBe('/staging/roms');
    expect(mockStartJobMutate).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: /Scan & Import/i }));
    expect(mockStartJobMutate).toHaveBeenCalledWith({
      folderPath: '/staging/roms',
      rootFolderPath: '/roms',
      mode: 'Move',
      autoAddMissingPlatforms: true,
      dryRun: false,
    });
  });

  it('displays active background job progress and allows cancelling', async () => {
    mockJobsData = [
      {
        jobId: 'job-123',
        commandId: 42,
        folderPath: '/staging/roms',
        rootFolderPath: '/roms',
        mode: 'move',
        autoAddMissingPlatforms: true,
        dryRun: false,
        state: 'importing',
        startedAtUtc: '2026-12-20T12:00:00Z',
        totalDiscoveredFiles: 100,
        processedCount: 40,
        verifiedCount: 35,
        importedCount: 30,
        skippedDuplicateCount: 8,
        skippedUnverifiedCount: 2,
        failedCount: 0,
        platformsProvisionedCount: 1,
        currentFile: 'Super Mario World.sfc',
        message: 'Importing...',
        affectedPlatformIds: [1],
        errors: [],
      },
    ];

    renderWithClient('/add/import', '/add/import');

    expect(screen.getByText(/Running in the background/i)).toBeInTheDocument();
    expect(screen.getByText(/40 \/ 100 processed/i)).toBeInTheDocument();
    expect(
      screen.getByText(/Current: Super Mario World\.sfc/i)
    ).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Cancel/i }));
    await waitFor(() => {
      expect(mockFetchJson).toHaveBeenCalledWith(
        expect.objectContaining({
          path: '/api/v5/import/smart/jobs/job-123/cancel',
          method: 'POST',
        })
      );
    });
  });

  it('renders completed dry-run preview and imports using cached scanId', () => {
    mockJobsData = [
      {
        jobId: 'preview-1',
        commandId: 50,
        folderPath: '/staging/roms',
        rootFolderPath: '/roms',
        mode: 'move',
        autoAddMissingPlatforms: true,
        dryRun: true,
        scanId: 'scan-abc',
        state: 'completed',
        startedAtUtc: '2026-12-20T12:00:00Z',
        completedAtUtc: '2026-12-20T12:00:10Z',
        totalDiscoveredFiles: 5,
        processedCount: 5,
        verifiedCount: 3,
        importedCount: 0,
        skippedDuplicateCount: 1,
        skippedUnverifiedCount: 1,
        failedCount: 0,
        platformsProvisionedCount: 0,
        affectedPlatformIds: [],
        errors: [],
        scanResult: {
          scanId: 'scan-abc',
          folderPath: '/staging/roms',
          totalFilesScanned: 5,
          verifiedCount: 3,
          duplicateCount: 1,
          unverifiedCount: 1,
          platforms: [
            {
              platformSlug: 'snes',
              platformName: 'Super Nintendo',
              platformCatalogId: 1002,
              existingPlatformId: 1,
              isNewPlatform: false,
              verifiedCount: 3,
              duplicateCount: 1,
              verifiedBytes: 4096,
              items: [],
            },
          ],
          unverifiedItems: [],
        },
      },
    ];

    renderWithClient('/add/import', '/add/import');

    expect(screen.getByText('Super Nintendo')).toBeInTheDocument();
    fireEvent.click(
      screen.getByRole('button', { name: /Import 3 Verified ROM/i })
    );

    expect(mockStartJobMutate).toHaveBeenCalledWith({
      folderPath: '/staging/roms',
      rootFolderPath: '/roms',
      mode: 'Move',
      autoAddMissingPlatforms: true,
      dryRun: false,
      scanId: 'scan-abc',
    });
  });
});
