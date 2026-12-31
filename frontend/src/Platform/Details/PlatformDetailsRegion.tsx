import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import { useAppDimension } from 'App/appStore';
import CommandNames from 'Commands/CommandNames';
import { useCommands, useExecuteCommand } from 'Commands/useCommands';
import IconButton from 'Components/Link/IconButton';
import {
  setGameOptions,
  setGameSort,
  useGameOptions,
} from 'Game/gameOptionsStore';
import { getQueryKey, useToggleGamesMonitored } from 'Game/useGame';
import { useRegionGames } from 'Game/useGames';
import usePrevious from 'Helpers/Hooks/usePrevious';
import { icons, sortDirections } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import InteractiveImportModal from 'InteractiveImport/InteractiveImportModal';
import OrganizePreviewModal from 'Organize/OrganizePreviewModal';
import PlatformHistoryModal from 'Platform/History/PlatformHistoryModal';
import { Statistics } from 'Platform/Platform';
import RegionInteractiveSearchModal from 'Platform/Search/RegionInteractiveSearchModal';
import {
  useSingleSeries,
  useToggleSeasonMonitored,
} from 'Platform/usePlatform';
import formatRegion from 'Region/formatRegion';
import { TableOptionsChangePayload } from 'typings/Table';
import { findCommand, isCommandExecuting } from 'Utilities/Command';
import translate from 'Utilities/String/translate';
import getToggledRange from 'Utilities/Table/getToggledRange';
import {
  getGameAchievementSummary,
  isPlatformRetroAchievementsSupported,
  useRetroAchievementsLibraryVersion,
} from './gameAchievementsHelper';
import PlatformDetailsRegionGrid from './PlatformDetailsRegionGrid';
import PlatformDetailsRegionHeader from './PlatformDetailsRegionHeader';
import PlatformDetailsRegionTable from './PlatformDetailsRegionTable';
import { buildRegionDisplayRows } from './platformRegionDisplayRows';
import {
  getSeasonStatistics,
  isPreReleaseLabel,
  isUpdateLabel,
  parseBaseGameAndVersion,
  parseMagazineBaseAndIssue,
} from './platformRegionGrouping';
import styles from './PlatformDetailsRegion.module.css';

function useIsSearching(platformId: number, regionNumber: number) {
  const { data: commands } = useCommands();
  return isCommandExecuting(
    findCommand(commands, {
      name: CommandNames.RegionSearch,
      platformId,
      regionNumber,
    })
  );
}

export type PlatformQuickFilter =
  | 'all'
  | 'owned'
  | 'missing'
  | 'verified'
  | 'retroAchievements'
  | 'retailOnly';

export type PlatformViewMode = 'table' | 'grid';

interface PlatformDetailsRegionProps {
  platformId: number;
  monitored: boolean;
  regionNumber: number;
  statistics?: Statistics;
  title?: string;
  isExpanded?: boolean;
  searchQuery?: string;
  quickFilter?: PlatformQuickFilter;
  viewMode?: PlatformViewMode;
  unverifiedRomFileIds?: Set<number>;
  onExpandPress: (regionNumber: number, isExpanded: boolean) => void;
}

function PlatformDetailsRegion({
  platformId,
  monitored,
  regionNumber,
  statistics = {} as Statistics,
  title,
  isExpanded,
  searchQuery = '',
  quickFilter = 'all',
  viewMode = 'table',
  unverifiedRomFileIds,
  onExpandPress,
}: PlatformDetailsRegionProps) {
  const executeCommand = useExecuteCommand();
  const platform = useSingleSeries(platformId)!;
  const {
    monitored: platformMonitored,
    path,
    titleSlug,
    collectionStrategy = 0,
    revisionPreference = 0,
  } = platform;
  const platformTitle = platform?.title;
  const { data: games } = useRegionGames(platformId, regionNumber);

  const { columns, sortKey, sortDirection } = useGameOptions();

  const isRaSupported = isPlatformRetroAchievementsSupported(
    titleSlug || platformTitle
  );
  const raLibraryVersion = useRetroAchievementsLibraryVersion(
    titleSlug || platformTitle
  );

  const normalizedSearch = searchQuery.trim().toLowerCase();
  const hasActiveFilter = Boolean(normalizedSearch) || quickFilter !== 'all';

  const filteredGames = useMemo(() => {
    if (!hasActiveFilter) {
      return games;
    }

    return games.filter((game) => {
      if (
        normalizedSearch &&
        !game.title.toLowerCase().includes(normalizedSearch)
      ) {
        return false;
      }

      if (quickFilter === 'owned') {
        return Boolean(game.hasFile || game.romFileId);
      }

      if (quickFilter === 'missing') {
        return !game.hasFile && !game.romFileId;
      }

      if (quickFilter === 'verified') {
        if (!game.hasFile && !game.romFileId) {
          return false;
        }

        if (game.romFileId && unverifiedRomFileIds?.has(game.romFileId)) {
          return false;
        }

        return true;
      }

      if (quickFilter === 'retroAchievements') {
        if (!isRaSupported) {
          return false;
        }

        const summary = getGameAchievementSummary(
          game.title,
          game.regionNumber,
          raLibraryVersion,
          titleSlug || platformTitle
        );

        return summary.tier !== 'none' && summary.total > 0;
      }

      if (quickFilter === 'retailOnly') {
        const { versionLabel } =
          regionNumber === 8
            ? parseMagazineBaseAndIssue(game)
            : parseBaseGameAndVersion(game);

        return (
          !isPreReleaseLabel(versionLabel, game.title, game.overview) &&
          !isUpdateLabel(versionLabel, game.title)
        );
      }

      return true;
    });
  }, [
    hasActiveFilter,
    games,
    normalizedSearch,
    quickFilter,
    unverifiedRomFileIds,
    isRaSupported,
    raLibraryVersion,
    titleSlug,
    platformTitle,
    regionNumber,
  ]);

  const effectiveColumns = useMemo(() => {
    if (!isRaSupported) {
      return columns.filter((col) => col.name !== 'achievements');
    }

    return columns;
  }, [columns, isRaSupported]);

  const isSmallScreen = useAppDimension('isSmallScreen');
  const isSearching = useIsSearching(platformId, regionNumber);

  const {
    isTogglingSeasonMonitored: isTogglingRegionMonitored,
    toggleSeasonMonitored: toggleRegionMonitored,
  } = useToggleSeasonMonitored(platformId);

  const { isToggling, togglingGameIds, toggleGamesMonitored } =
    useToggleGamesMonitored(getQueryKey('games')!);

  const { sizeOnDisk = 0 } = statistics;

  const {
    gameCount,
    romFileCount,
    totalGameCount,
    monitoredGameCount,
    hasMonitoredGames,
  } = getSeasonStatistics(games);

  const previousRomFileCount = usePrevious(romFileCount);

  const [isOrganizeModalOpen, setIsOrganizeModalOpen] = useState(false);
  const [isManageGamesOpen, setIsManageGamesOpen] = useState(false);
  const [isHistoryModalOpen, setIsHistoryModalOpen] = useState(false);
  const [isInteractiveSearchModalOpen, setIsInteractiveSearchModalOpen] =
    useState(false);
  const [expandedGameGroups, setExpandedGameGroups] = useState<
    Record<string, boolean>
  >({});

  const lastToggledGame = useRef<number | null>(null);
  const hasSetInitialExpand = useRef(false);
  const gamesContainerRef = useRef<HTMLDivElement>(null);

  const regionTitle =
    formatRegion(regionNumber, false, titleSlug) ??
    translate('RegionNumberToken', { regionNumber });

  const isCompletionist =
    String(collectionStrategy) === 'preservationist' ||
    Number(collectionStrategy) === 1;
  const preferOriginalRelease =
    String(revisionPreference) === 'initialRelease' ||
    Number(revisionPreference) === 1;

  const toggleGroupExpand = useCallback((groupKey: string) => {
    setExpandedGameGroups((prev) => ({
      ...prev,
      [groupKey]: !prev[groupKey],
    }));
  }, []);

  const displayRows = useMemo(() => {
    if (!isExpanded) {
      return [];
    }

    return buildRegionDisplayRows({
      games: filteredGames,
      regionNumber,
      isCompletionist,
      preferOriginalRelease,
      expandedGameGroups,
    });
  }, [
    isExpanded,
    filteredGames,
    isCompletionist,
    preferOriginalRelease,
    expandedGameGroups,
    regionNumber,
  ]);

  const handleMonitorRegionPress = useCallback(
    (value: boolean) => {
      toggleRegionMonitored({
        regionNumber,
        monitored: value,
      });
    },
    [regionNumber, toggleRegionMonitored]
  );

  const handleExpandPress = useCallback(() => {
    onExpandPress(regionNumber, !isExpanded);
  }, [regionNumber, isExpanded, onExpandPress]);

  const handleMonitorGamePress = useCallback(
    (gameId: number, value: boolean, { shiftKey }: { shiftKey: boolean }) => {
      const lastToggled = lastToggledGame.current;
      const gameIds = new Set([gameId]);

      if (shiftKey && lastToggled) {
        const { lower, upper } = getToggledRange(games, gameId, lastToggled);

        for (let i = lower; i < upper; i++) {
          gameIds.add(games[i].id);
        }
      }

      lastToggledGame.current = gameId;

      toggleGamesMonitored({
        gameIds: Array.from(gameIds),
        monitored: value,
      });
    },
    [games, toggleGamesMonitored]
  );

  const handleSearchPress = useCallback(() => {
    executeCommand({
      name: CommandNames.RegionSearch,
      platformId,
      regionNumber,
    });
  }, [platformId, regionNumber, executeCommand]);

  const handleOrganizePress = useCallback(() => {
    setIsOrganizeModalOpen(true);
  }, []);

  const handleOrganizeModalClose = useCallback(() => {
    setIsOrganizeModalOpen(false);
  }, []);

  const handleManageGamesPress = useCallback(() => {
    setIsManageGamesOpen(true);
  }, []);

  const handleManageGamesModalClose = useCallback(() => {
    setIsManageGamesOpen(false);
  }, []);

  const handleHistoryPress = useCallback(() => {
    setIsHistoryModalOpen(true);
  }, []);

  const handleHistoryModalClose = useCallback(() => {
    setIsHistoryModalOpen(false);
  }, []);

  const handleInteractiveSearchPress = useCallback(() => {
    setIsInteractiveSearchModalOpen(true);
  }, []);

  const handleInteractiveSearchModalClose = useCallback(() => {
    setIsInteractiveSearchModalOpen(false);
  }, []);

  const handleSortPress = useCallback(
    (nextSortKey: string, nextSortDirection?: SortDirection) => {
      setGameSort({
        sortKey: nextSortKey,
        sortDirection: nextSortDirection,
      });
    },
    []
  );

  const handleTableOptionChange = useCallback(
    (payload: TableOptionsChangePayload) => {
      setGameOptions(payload);
    },
    []
  );

  useEffect(() => {
    if (hasSetInitialExpand.current || games.length === 0) {
      return;
    }

    hasSetInitialExpand.current = true;

    onExpandPress(regionNumber, false);
  }, [games, platformId, regionNumber, onExpandPress]);

  useEffect(() => {
    if ((previousRomFileCount ?? 0) > 0 && romFileCount === 0) {
      setIsOrganizeModalOpen(false);
      setIsManageGamesOpen(false);
    }
  }, [romFileCount, previousRomFileCount]);

  if (
    (games && games.length === 0) ||
    (statistics?.totalGameCount === 0 && (!games || games.length === 0)) ||
    (hasActiveFilter && filteredGames.length === 0)
  ) {
    return null;
  }

  return (
    <div className={styles.season}>
      <PlatformDetailsRegionHeader
        platformId={platformId}
        regionNumber={regionNumber}
        regionTitle={regionTitle}
        title={title}
        monitored={monitored}
        platformMonitored={platformMonitored}
        isTogglingRegionMonitored={isTogglingRegionMonitored}
        isExpanded={isExpanded}
        isSmallScreen={isSmallScreen}
        isSearching={isSearching}
        gameCount={gameCount}
        romFileCount={romFileCount}
        totalGameCount={totalGameCount}
        monitoredGameCount={monitoredGameCount}
        hasMonitoredGames={hasMonitoredGames}
        sizeOnDisk={sizeOnDisk}
        onMonitorRegionPress={handleMonitorRegionPress}
        onExpandPress={handleExpandPress}
        onSearchPress={handleSearchPress}
        onInteractiveSearchPress={handleInteractiveSearchPress}
        onOrganizePress={handleOrganizePress}
        onManageGamesPress={handleManageGamesPress}
        onHistoryPress={handleHistoryPress}
      />

      <div>
        {isExpanded ? (
          <div ref={gamesContainerRef} className={styles.games}>
            {displayRows.length && viewMode === 'grid' ? (
              <PlatformDetailsRegionGrid
                platformId={platformId}
                regionNumber={regionNumber}
                displayRows={displayRows}
                resetKey={`${searchQuery}|${quickFilter}|${viewMode}`}
              />
            ) : null}
            {displayRows.length && viewMode !== 'grid' ? (
              <PlatformDetailsRegionTable
                containerRef={gamesContainerRef}
                isExpanded={Boolean(isExpanded)}
                displayRows={displayRows}
                columns={effectiveColumns}
                sortKey={sortKey}
                sortDirection={sortDirection}
                isToggling={isToggling}
                togglingGameIds={togglingGameIds}
                onSortPress={handleSortPress}
                onTableOptionChange={handleTableOptionChange}
                onToggleGroupExpand={toggleGroupExpand}
                onMonitorGamePress={handleMonitorGamePress}
              />
            ) : null}
            {!displayRows.length ? (
              <div className={styles.noGames}>
                {translate('NoGamesInThisRegion')}
              </div>
            ) : null}

            <div className={styles.collapseButtonContainer}>
              <IconButton
                iconClassName={styles.collapseButtonIcon}
                name={icons.COLLAPSE}
                size={20}
                title={translate('HideGames')}
                aria-label={translate('HideGames')}
                onPress={handleExpandPress}
              />
            </div>
          </div>
        ) : null}
      </div>

      <OrganizePreviewModal
        isOpen={isOrganizeModalOpen}
        platformId={platformId}
        regionNumber={regionNumber}
        onModalClose={handleOrganizeModalClose}
      />

      <InteractiveImportModal
        isOpen={isManageGamesOpen}
        platformId={platformId}
        regionNumber={regionNumber}
        title={regionTitle}
        folder={path}
        initialSortKey="relativePath"
        initialSortDirection={sortDirections.DESCENDING}
        showSeries={false}
        allowSeriesChange={false}
        showDelete={true}
        showImportMode={false}
        modalTitle={translate('ManageGames')}
        onModalClose={handleManageGamesModalClose}
      />

      <PlatformHistoryModal
        isOpen={isHistoryModalOpen}
        platformId={platformId}
        regionNumber={regionNumber}
        onModalClose={handleHistoryModalClose}
      />

      <RegionInteractiveSearchModal
        isOpen={isInteractiveSearchModalOpen}
        gameCount={totalGameCount}
        platformId={platformId}
        regionNumber={regionNumber}
        onModalClose={handleInteractiveSearchModalClose}
      />
    </div>
  );
}

export default PlatformDetailsRegion;
