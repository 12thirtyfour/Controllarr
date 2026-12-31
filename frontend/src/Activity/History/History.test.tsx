import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import History from './History';

const mockGoToPage = vi.fn();
const mockUseHistory = vi.fn();

const mockPlatforms = [
  { id: 1, title: 'Nintendo 64', titleSlug: 'nintendo-64' },
  { id: 2, title: 'Super Nintendo', titleSlug: 'snes' },
];

const mockRecords = [
  {
    id: 1,
    gameId: 101,
    platformId: 1,
    sourceTitle: 'Super Mario 64 (USA).z64',
    languages: [],
    quality: {},
    qualityCutoffNotMet: false,
    date: '2026-01-01T00:00:00Z',
    downloadId: 'dl-1',
    eventType: 'grabbed',
    data: { indexer: 'Internet Archive' },
  },
  {
    id: 2,
    gameId: 102,
    platformId: 2,
    sourceTitle: 'Chrono Trigger (USA).sfc',
    languages: [],
    quality: {},
    qualityCutoffNotMet: false,
    date: '2026-01-02T00:00:00Z',
    downloadId: 'dl-2',
    eventType: 'downloadFolderImported',
    data: { downloadClientName: 'SABnzbd' },
  },
];

vi.mock('Utilities/String/translate', () => ({
  default: (key: string) => key,
}));

vi.mock('Filters/useCustomFilters', () => ({
  useCustomFiltersList: () => [],
}));

vi.mock('Components/Table/TableOptions/TableOptionsModal', () => ({
  default: () => null,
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

vi.mock('Components/Page/Toolbar/PageToolbar', () => ({
  default: () => <div data-testid="toolbar" />,
}));

vi.mock('Platform/usePlatform', () => ({
  default: () => ({
    data: mockPlatforms,
    seriesMap: new Map(mockPlatforms.map((p) => [p.id, p])),
  }),
}));

vi.mock('Game/useGames', () => ({
  default: () => ({
    data: [
      { id: 101, title: 'Super Mario 64' },
      { id: 102, title: 'Chrono Trigger' },
    ],
    isFetching: false,
    isFetched: true,
    error: null,
  }),
}));

vi.mock('./useHistory', () => ({
  default: (platformId?: number) => {
    mockUseHistory(platformId);
    const records = platformId
      ? mockRecords.filter((r) => r.platformId === platformId)
      : mockRecords;

    return {
      records,
      totalPages: 1,
      totalRecords: records.length,
      error: null,
      isFetching: false,
      isFetched: true,
      isLoading: false,
      page: 1,
      goToPage: mockGoToPage,
      refetch: vi.fn(),
    };
  },
  useFilters: () => [],
}));

vi.mock('./HistoryRow', () => ({
  default: ({ sourceTitle }: { sourceTitle: string }) => (
    <tr>
      <td>{sourceTitle}</td>
    </tr>
  ),
}));

describe('History inline filter bar', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('filters history by platform dropdown and inline text search', () => {
    render(
      <MemoryRouter>
        <History />
      </MemoryRouter>
    );

    expect(screen.getByText('Super Mario 64 (USA).z64')).toBeInTheDocument();
    expect(screen.getByText('Chrono Trigger (USA).sfc')).toBeInTheDocument();

    // Filter by platform dropdown (passes platformId to useHistory and resets page to 1)
    const platformSelect = screen.getByDisplayValue('All Platforms');
    fireEvent.change(platformSelect, { target: { value: '1' } });

    expect(mockUseHistory).toHaveBeenLastCalledWith(1);
    expect(mockGoToPage).toHaveBeenCalledWith(1);
    expect(screen.getByText('Super Mario 64 (USA).z64')).toBeInTheDocument();
    expect(
      screen.queryByText('Chrono Trigger (USA).sfc')
    ).not.toBeInTheDocument();

    // Clear filter
    fireEvent.click(screen.getByRole('button', { name: 'Clear' }));
    expect(screen.getByText('Chrono Trigger (USA).sfc')).toBeInTheDocument();

    // Filter by inline text search
    const searchInput = screen.getByPlaceholderText(
      'Filter history by game, release, or indexer...'
    );
    fireEvent.change(searchInput, { target: { value: 'sabnzbd' } });

    expect(
      screen.queryByText('Super Mario 64 (USA).z64')
    ).not.toBeInTheDocument();
    expect(screen.getByText('Chrono Trigger (USA).sfc')).toBeInTheDocument();
  });
});
