import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import ImportPlatform from './ImportPlatform';

const mockScanMutate = vi.fn();
const mockExecuteMutate = vi.fn();
let capturedScanOnSuccess: ((data: unknown) => void) | undefined;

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
  default: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

vi.mock('Components/Page/PageContentBody', () => ({
  default: ({ children }: { children: React.ReactNode }) => <div>{children}</div>,
}));

vi.mock('Components/Page/PageHeading', () => ({
  default: ({ title }: { title: string }) => <h1>{title}</h1>,
}));

vi.mock('System/Status/useSystemStatus', () => ({
  useIsWindows: () => false,
}));

vi.mock('ImportFolder/useImportFolders', () => ({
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

vi.mock('RootFolder/useRootFolders', () => ({
  default: () => ({
    data: [{ id: 1, path: '/roms', accessible: true, isEmpty: false, unmappedFolders: [] }],
  }),
  useRootFolder: () => ({
    data: undefined,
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

vi.mock('Helpers/Hooks/useApiMutation', () => ({
  default: ({
    path,
    mutationOptions,
  }: {
    path: string;
    mutationOptions?: { onSuccess?: (data: unknown, variables?: unknown) => void };
  }) => {
    if (path === '/import/smart/scan') {
      capturedScanOnSuccess = mutationOptions?.onSuccess;
      return {
        mutate: (variables: unknown) => {
          mockScanMutate(variables);
          capturedScanOnSuccess?.({
            folderPath: (variables as { folderPath: string }).folderPath,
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
          });
        },
        isPending: false,
        error: null,
      };
    }

    return {
      mutate: mockExecuteMutate,
      isPending: false,
      error: null,
    };
  },
}));

describe('ImportPlatform', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    capturedScanOnSuccess = undefined;
  });

  it('asks for the base folder on /add/import without auto-scanning and scans only on click', () => {
    render(
      <MemoryRouter initialEntries={['/add/import']}>
        <Routes>
          <Route path="/add/import" element={<ImportPlatform />} />
        </Routes>
      </MemoryRouter>
    );

    const input = screen.getByLabelText('scanFolderPath') as HTMLInputElement;
    const scanButton = screen.getByRole('button', { name: /Scan Folder/i });

    expect(input.value).toBe('');
    expect(scanButton).toBeDisabled();
    expect(mockScanMutate).not.toHaveBeenCalled();

    fireEvent.change(input, { target: { value: '/incoming/roms' } });
    expect(scanButton).not.toBeDisabled();
    expect(mockScanMutate).not.toHaveBeenCalled();

    fireEvent.click(scanButton);
    expect(mockScanMutate).toHaveBeenCalledTimes(1);
    expect(mockScanMutate).toHaveBeenCalledWith({ folderPath: '/incoming/roms' });
    expect(screen.getByText('Super Nintendo')).toBeInTheDocument();

    // Changing the folder clears prior scan results so stale results cannot be imported.
    fireEvent.change(input, { target: { value: '/incoming/other' } });
    expect(screen.queryByText('Super Nintendo')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Import 3 Verified ROM/i })).not.toBeInTheDocument();
  });

  it('pre-fills saved folder on /add/import/:rootFolderId without auto-scanning on mount', () => {
    render(
      <MemoryRouter initialEntries={['/add/import/7']}>
        <Routes>
          <Route path="/add/import/:rootFolderId" element={<ImportPlatform />} />
        </Routes>
      </MemoryRouter>
    );

    const input = screen.getByLabelText('scanFolderPath') as HTMLInputElement;
    expect(input.value).toBe('/staging/roms');
    expect(mockScanMutate).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: /Scan Folder/i }));
    expect(mockScanMutate).toHaveBeenCalledWith({ folderPath: '/staging/roms' });
  });
});
