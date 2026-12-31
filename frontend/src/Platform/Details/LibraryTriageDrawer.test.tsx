import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { describe, expect, it, vi } from 'vitest';
import LibraryTriageDrawer from './LibraryTriageDrawer';

const mockRefetch = vi.fn();
const mockMove = vi.fn();
const mockAddAndMove = vi.fn();
const mockDelete = vi.fn();
const mockIgnore = vi.fn();

vi.mock('Commands/useCommands', () => ({
  useExecuteCommand: () => ({
    executeCommand: vi.fn(),
    isExecuting: false,
  }),
}));

vi.mock('Components/Modal/Modal', () => ({
  default: ({
    isOpen,
    children,
  }: {
    isOpen: boolean;
    children: React.ReactNode;
  }) => (isOpen ? <div role="dialog">{children}</div> : null),
}));

vi.mock('Platform/usePlatform', () => ({
  usePlatformIndex: () => ({
    data: [
      { id: 1, title: 'Super Nintendo' },
      { id: 2, title: 'Neo Geo' },
    ],
  }),
}));

vi.mock('Helpers/Hooks/useApiQuery', () => ({
  default: () => ({
    data: {
      platformId: 1,
      platformTitle: 'Super Nintendo',
      platformSlug: 'snes',
      platformPath: '/roms/snes',
      totalUnmappedCount: 2,
      duplicateCount: 1,
      misfiledCount: 1,
      unverifiedCount: 0,
      corruptCount: 0,
      ignoredCount: 0,
      reclaimableBytes: 2048,
      items: [
        {
          filePath: '/roms/snes/dup.sfc',
          relativePath: 'dup.sfc',
          fileName: 'dup.sfc',
          size: 2048,
          category: 'duplicate',
          reason: 'Matches existing tracked ROM',
          isIgnored: false,
        },
        {
          filePath: '/roms/snes/misfiled.zip',
          relativePath: 'misfiled.zip',
          fileName: 'misfiled.zip',
          size: 4096,
          category: 'misfiled',
          reason: 'Matches Neo Geo DAT',
          isIgnored: false,
          suggestedPlatformId: 2,
          suggestedPlatformName: 'Neo Geo',
        },
        {
          filePath: '/roms/snes/gba_game.gba',
          relativePath: 'gba_game.gba',
          fileName: 'gba_game.gba',
          size: 8192,
          category: 'misfiled',
          reason: 'Matches Game Boy Advance DAT',
          isIgnored: false,
          suggestedPlatformSlug: 'gba',
          suggestedPlatformName: 'Game Boy Advance',
        },
      ],
    },
    isFetching: false,
    error: null,
    refetch: mockRefetch,
  }),
}));

vi.mock('Helpers/Hooks/useApiMutation', () => ({
  default: ({ path }: { path: string }) => {
    if (path.includes('add-and-move')) {
      return { mutate: mockAddAndMove, isPending: false };
    }

    if (path.includes('move')) {
      return { mutate: mockMove, isPending: false };
    }

    if (path.includes('delete')) {
      return { mutate: mockDelete, isPending: false };
    }

    return { mutate: mockIgnore, isPending: false };
  },
}));

describe('LibraryTriageDrawer', () => {
  it('renders triage items and filters by search query', () => {
    render(
      <LibraryTriageDrawer
        isOpen={true}
        platformId={1}
        platformTitle="Super Nintendo"
        onModalClose={vi.fn()}
      />
    );

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByText('dup.sfc')).toBeInTheDocument();
    expect(screen.getByText('misfiled.zip')).toBeInTheDocument();

    const searchInput = screen.getByPlaceholderText(/filter/i);
    fireEvent.change(searchInput, { target: { value: 'misfiled' } });

    expect(screen.queryByText('dup.sfc')).not.toBeInTheDocument();
    expect(screen.getByText('misfiled.zip')).toBeInTheDocument();
  });

  it('deletes duplicates when API returns lowercase category enums', () => {
    render(
      <LibraryTriageDrawer
        isOpen={true}
        platformId={1}
        platformTitle="Super Nintendo"
        onModalClose={vi.fn()}
      />
    );

    fireEvent.click(
      screen.getByRole('button', { name: /Delete All Duplicates/i })
    );

    expect(mockDelete).toHaveBeenCalledWith(
      { filePaths: ['/roms/snes/dup.sfc'] },
      expect.any(Object)
    );
  });

  it('provisions unadded platform and moves misfiled ROM when clicking Add Platform & Move', () => {
    render(
      <LibraryTriageDrawer
        isOpen={true}
        platformId={1}
        platformTitle="Super Nintendo"
        onModalClose={vi.fn()}
      />
    );

    fireEvent.click(
      screen.getByRole('button', { name: /Add Game Boy Advance & Move/i })
    );

    expect(mockAddAndMove).toHaveBeenCalledWith(
      {
        filePaths: ['/roms/snes/gba_game.gba'],
        targetPlatformSlug: 'gba',
      },
      expect.any(Object)
    );
  });
});
