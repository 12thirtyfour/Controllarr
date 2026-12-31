import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import React from 'react';
import { describe, expect, it, vi } from 'vitest';
import InteractiveImportModalContent from './InteractiveImportModalContent';

vi.mock('Commands/useCommands', () => ({
  useExecuteCommand: () => vi.fn(),
}));

vi.mock('InteractiveImport/interactiveImportOptionsStore', () => ({
  setInteractiveImportOption: vi.fn(),
  setInteractiveImportSort: vi.fn(),
  useInteractiveImportOptions: () => ({
    sortKey: 'relativePath',
    sortDirection: 'ascending',
    importMode: 'move',
  }),
}));

vi.mock('InteractiveImport/useInteractiveImport', () => ({
  default: () => ({
    data: [],
    isFetching: false,
    isFetched: true,
    error: null,
    refetch: vi.fn(),
  }),
  useReprocessInteractiveImportItems: () => ({
    reprocessItems: vi.fn(),
    isReprocessing: false,
  }),
  useUpdateInteractiveImportItem: () => vi.fn(),
  useUpdateInteractiveImportItems: () => vi.fn(),
}));

vi.mock('RomFile/useRomFiles', () => ({
  useDeleteRomFiles: () => ({
    deleteRomFiles: vi.fn(),
    isDeletingRomFiles: false,
  }),
  useUpdateRomFiles: () => ({
    updateRomFiles: vi.fn(),
    isUpdatingRomFiles: false,
  }),
}));

describe('InteractiveImportModalContent', () => {
  it('renders modal title and empty state when no ROM files are found', () => {
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <InteractiveImportModalContent
          modalTitle="Manual Import"
          folder="/downloads/roms"
          onModalClose={vi.fn()}
        />
      </QueryClientProvider>
    );

    expect(screen.getByText(/Manual Import/)).toBeInTheDocument();
    expect(
      screen.getByText(/InteractiveImportNoFilesFound/i)
    ).toBeInTheDocument();
  });
});
