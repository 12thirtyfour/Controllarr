import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import ProwlarrSyncModalContent from './ProwlarrSyncModalContent';

const mockInvalidateQueries = vi.fn();
const mockMutate = vi.fn();

vi.mock('@tanstack/react-query', () => ({
  useQueryClient: () => ({
    invalidateQueries: mockInvalidateQueries,
  }),
}));

vi.mock('Helpers/Hooks/useApiQuery', () => ({
  default: () => ({
    data: {
      url: 'http://localhost:9696',
      apiKey: 'prowlarr-key',
      syncUsenet: true,
      syncTorrent: true,
      onlyGameCategories: false,
      removeStaleIndexers: false,
    },
  }),
}));

vi.mock('Helpers/Hooks/useApiMutation', () => ({
  default: ({
    path,
    mutationOptions,
  }: {
    path: string;
    mutationOptions?: { onSuccess?: (data: unknown) => void };
  }) => ({
    mutate: (payload: unknown) => {
      mockMutate(path, payload);

      if (path === '/prowlarr/test') {
        mutationOptions?.onSuccess?.({
          success: true,
          message: 'Connected to Prowlarr 1.24.0 (2 indexer(s)).',
          appName: 'Prowlarr',
          version: '1.24.0',
          indexerCount: 2,
        });
      } else if (path === '/prowlarr/indexers') {
        mutationOptions?.onSuccess?.([
          {
            id: 1,
            name: 'NZBgeek',
            protocol: 'usenet',
            enable: true,
            supportsRss: true,
            supportsSearch: true,
            priority: 25,
            hasConsoleCategories: true,
            consoleCategories: [1000, 1010],
            alreadySynced: false,
          },
          {
            id: 2,
            name: '1337x',
            protocol: 'torrent',
            enable: true,
            supportsRss: true,
            supportsSearch: true,
            priority: 25,
            hasConsoleCategories: true,
            consoleCategories: [1030],
            alreadySynced: true,
            syncedIndexerId: 12,
          },
        ]);
      } else if (path === '/prowlarr/sync') {
        mutationOptions?.onSuccess?.({
          success: true,
          message:
            'Prowlarr sync complete: 1 added, 1 updated, 0 removed, 0 skipped.',
          addedCount: 1,
          updatedCount: 1,
          removedCount: 0,
          skippedCount: 0,
          warnings: [],
        });
      }
    },
    isPending: false,
  }),
}));

describe('ProwlarrSyncModalContent', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('loads discovered usenet and torrent indexers and syncs them', () => {
    render(<ProwlarrSyncModalContent onModalClose={vi.fn()} />);

    expect(
      screen.getByDisplayValue('http://localhost:9696')
    ).toBeInTheDocument();
    expect(screen.getByDisplayValue('prowlarr-key')).toBeInTheDocument();

    fireEvent.click(
      screen.getByRole('button', { name: /ProwlarrTestAndLoadIndexers/i })
    );

    expect(
      screen.getByText(/Connected to Prowlarr 1.24.0 \(2 indexer\(s\)\)/i)
    ).toBeInTheDocument();
    expect(screen.getByText('NZBgeek')).toBeInTheDocument();
    expect(screen.getByText('1337x')).toBeInTheDocument();

    fireEvent.click(
      screen.getByRole('button', { name: /ProwlarrSyncIndexers/i })
    );

    expect(mockMutate).toHaveBeenCalledWith('/prowlarr/sync', {
      url: 'http://localhost:9696',
      apiKey: 'prowlarr-key',
      syncUsenet: true,
      syncTorrent: true,
      onlyGameCategories: false,
      removeStaleIndexers: false,
      selectedIndexerIds: [1, 2],
    });
    expect(mockInvalidateQueries).toHaveBeenCalledWith({
      queryKey: ['/indexer'],
    });
    expect(
      screen.getByText(
        /Prowlarr sync complete: 1 added, 1 updated, 0 removed, 0 skipped./i
      )
    ).toBeInTheDocument();
  });
});
