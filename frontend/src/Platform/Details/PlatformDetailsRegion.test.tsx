import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import React from 'react';
import { describe, expect, it, vi } from 'vitest';
import PlatformDetailsRegion from './PlatformDetailsRegion';

const mockToggleSeasonMonitored = vi.fn();

vi.mock('App/appStore', () => ({
  useAppDimension: () => false,
}));

vi.mock('Commands/useCommands', () => ({
  useCommands: () => ({ data: [] }),
  useExecuteCommand: () => vi.fn(),
}));

vi.mock('Game/gameOptionsStore', () => ({
  setGameOptions: vi.fn(),
  setGameSort: vi.fn(),
  useGameOptions: () => ({
    sortKey: 'title',
    sortDirection: 'ascending',
    columns: [{ name: 'title', label: 'Title', isVisible: true }],
  }),
}));

vi.mock('Game/useGame', () => ({
  getQueryKey: (path: string) => [path],
  useToggleGamesMonitored: () => ({
    toggleGamesMonitored: vi.fn(),
    isTogglingGames: false,
  }),
}));

vi.mock('Game/useGames', () => ({
  useRegionGames: () => ({
    data: [
      {
        id: 101,
        seriesId: 1,
        seasonNumber: 1,
        title: 'Super Mario World (USA)',
        monitored: true,
        hasFile: true,
        romFileId: 10,
        episodeFileId: 10,
      },
    ],
    isFetching: false,
  }),
}));

vi.mock('Platform/usePlatform', () => ({
  useSingleSeries: () => ({
    id: 1,
    title: 'Super Nintendo',
    titleSlug: 'snes',
    path: '/roms/snes',
    monitored: true,
  }),
  useToggleSeasonMonitored: () => ({
    toggleSeasonMonitored: mockToggleSeasonMonitored,
    isTogglingSeason: false,
  }),
}));

vi.mock('InteractiveImport/InteractiveImportModal', () => ({
  default: () => null,
}));

vi.mock('Organize/OrganizePreviewModal', () => ({
  default: () => null,
}));

vi.mock('Platform/History/PlatformHistoryModal', () => ({
  default: () => null,
}));

vi.mock('Platform/Search/RegionInteractiveSearchModal', () => ({
  default: () => null,
}));

vi.mock('./GameRow', () => ({
  default: ({ title }: { title: string }) => <tr><td>{title}</td></tr>,
}));

describe('PlatformDetailsRegion', () => {
  it('renders region header and toggles expand/collapse on click', () => {
    const onExpandPress = vi.fn();
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <PlatformDetailsRegion
          seriesId={1}
          monitored={true}
          seasonNumber={1}
          title="USA"
          isExpanded={false}
          onExpandPress={onExpandPress}
          statistics={{
            seasonCount: 1,
            romFileCount: 1,
            gameCount: 1,
            totalGameCount: 1,
            monitoredGameCount: 1,
            sizeOnDisk: 1024,
            percentOfGames: 100,
            releaseGroups: [],
            releaseTypes: [],
            romFileQualities: [],
          }}
        />
      </QueryClientProvider>
    );

    expect(screen.getByText('US')).toBeInTheDocument();

    const expandButton = screen.getByTitle('ShowGames').closest('button');
    expect(expandButton).not.toBeNull();
    fireEvent.click(expandButton!);
    expect(onExpandPress).toHaveBeenCalledWith(1, true);
  });
});
