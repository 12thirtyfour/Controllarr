import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import Missing from './Missing';

const mockPlatforms = [
  { id: 1, title: 'Nintendo 64', titleSlug: 'nintendo-64' },
  { id: 2, title: 'Super Nintendo', titleSlug: 'snes' },
];

const mockRecords = [
  {
    id: 101,
    platformId: 1,
    title: 'Super Mario 64',
    regionNumber: 1,
    monitored: true,
    hasFile: false,
  },
  {
    id: 102,
    platformId: 2,
    title: 'Chrono Trigger',
    regionNumber: 1,
    monitored: true,
    hasFile: false,
  },
];

vi.mock('Utilities/String/translate', () => ({
  default: (key: string) => key,
}));

vi.mock('Activity/Queue/Details/QueueDetailsProvider', () => ({
  default: ({ children }: { children: React.ReactNode }) => <>{children}</>,
}));

vi.mock('Commands/useCommands', () => ({
  useCommandExecuting: () => false,
  useExecuteCommand: () => vi.fn(),
}));

vi.mock('Filters/useCustomFilters', () => ({
  useCustomFiltersList: () => [],
}));

vi.mock('Game/useGame', () => ({
  useToggleGamesMonitored: () => ({
    toggleGamesMonitored: vi.fn(),
    isToggling: false,
  }),
}));

vi.mock('InteractiveImport/InteractiveImportModal', () => ({
  default: () => null,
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

vi.mock('./useMissing', () => ({
  default: () => ({
    records: mockRecords,
    totalPages: 1,
    totalRecords: mockRecords.length,
    error: null,
    isFetching: false,
    isLoading: false,
    page: 1,
    goToPage: vi.fn(),
    refetch: vi.fn(),
    filters: [],
  }),
  FILTERS: [],
  useFilters: () => [],
}));

vi.mock('./MissingRow', () => ({
  default: ({ title }: { title: string }) => (
    <tr>
      <td>{title}</td>
    </tr>
  ),
}));

describe('Missing inline filter bar', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('filters missing games by inline title search and platform dropdown', () => {
    render(
      <MemoryRouter>
        <Missing />
      </MemoryRouter>
    );

    expect(screen.getByText('Super Mario 64')).toBeInTheDocument();
    expect(screen.getByText('Chrono Trigger')).toBeInTheDocument();

    // Filter by platform
    const platformSelect = screen.getByDisplayValue('All Platforms');
    fireEvent.change(platformSelect, { target: { value: '2' } });

    expect(screen.queryByText('Super Mario 64')).not.toBeInTheDocument();
    expect(screen.getByText('Chrono Trigger')).toBeInTheDocument();

    // Clear filter
    fireEvent.click(screen.getByRole('button', { name: 'Clear' }));
    expect(screen.getByText('Super Mario 64')).toBeInTheDocument();
    expect(screen.getByText('Chrono Trigger')).toBeInTheDocument();

    // Filter by inline title search
    const searchInput = screen.getByPlaceholderText(
      'Filter missing games by title...'
    );
    fireEvent.change(searchInput, { target: { value: 'mario' } });

    expect(screen.getByText('Super Mario 64')).toBeInTheDocument();
    expect(screen.queryByText('Chrono Trigger')).not.toBeInTheDocument();
  });
});
