import classNames from 'classnames';
import React, {
  useCallback,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import {
  normalizeRegionOrder,
  parseHiddenRegions,
  useAddPlatformOption,
} from 'AddPlatform/addPlatformOptionsStore';
import CommandNames from 'Commands/CommandNames';
import { useCommands, useExecuteCommand } from 'Commands/useCommands';
import Alert from 'Components/Alert';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import useGames from 'Game/useGames';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import usePrevious from 'Helpers/Hooks/usePrevious';
import {
  resolveConsoleThemeFromSlug,
  setActivePlatformTheme,
} from 'Helpers/Hooks/useTheme';
import { kinds, sortDirections } from 'Helpers/Props';
import InteractiveImportModal from 'InteractiveImport/InteractiveImportModal';
import OrganizePreviewModal from 'Organize/OrganizePreviewModal';
import DeletePlatformModal from 'Platform/Delete/DeletePlatformModal';
import EditPlatformModal from 'Platform/Edit/EditPlatformModal';
import PlatformHistoryModal from 'Platform/History/PlatformHistoryModal';
import MonitoringOptionsModal from 'Platform/MonitoringOptions/MonitoringOptionsModal';
import { Statistics } from 'Platform/Platform';
import RegionInteractiveSearchModal from 'Platform/Search/RegionInteractiveSearchModal';
import usePlatform, {
  useSingleSeries,
  useToggleSeriesMonitored,
} from 'Platform/usePlatform';
import useRomFiles from 'RomFile/useRomFiles';
import { useMediaManagementSettingsValues } from 'Settings/MediaManagement/useMediaManagementSettings';
import { useUiSettingsValues } from 'Settings/UI/useUiSettings';
import sortByProp from 'Utilities/Array/sortByProp';
import { findCommand, isCommandExecuting } from 'Utilities/Command';
import {
  registerPagePopulator,
  unregisterPagePopulator,
} from 'Utilities/pagePopulator';
import filterAlternateTitles from 'Utilities/Platform/filterAlternateTitles';
import translate from 'Utilities/String/translate';
import toggleSelected from 'Utilities/Table/toggleSelected';
import { isPlatformRetroAchievementsSupported } from './gameAchievementsHelper';
import LibraryTriageDrawer, {
  LibraryTriageScanResult,
} from './LibraryTriageDrawer';
import PlatformBiosSection from './PlatformBiosSection';
import PlatformDetailsHero from './PlatformDetailsHero';
import PlatformDetailsProvider from './PlatformDetailsProvider';
import PlatformDetailsRegion, {
  PlatformQuickFilter,
  PlatformViewMode,
} from './PlatformDetailsRegion';
import PlatformDetailsToolbar from './PlatformDetailsToolbar';
import { ExpandedState, isDiscBasedPlatform } from './platformDetailsUtils';
import PlatformFilterBar from './PlatformFilterBar';
import RetroAchievementsShowcaseModal from './RetroAchievementsShowcaseModal';
import styles from './PlatformDetails.module.css';

interface PlatformDetailsProps {
  platformId: number;
}

function PlatformDetails({ platformId }: PlatformDetailsProps) {
  const executeCommand = useExecuteCommand();

  const platform = useSingleSeries(platformId);
  const {
    toggleSeriesMonitored: togglePlatformMonitored,
    isTogglingSeriesMonitored: isTogglingPlatformMonitored,
  } = useToggleSeriesMonitored(platformId);
  const { data: allPlatforms } = usePlatform();
  const uiSettings = useUiSettingsValues();
  const consoleRegion = uiSettings?.consoleRegion;

  useLayoutEffect(() => {
    const consoleTheme = resolveConsoleThemeFromSlug(
      platform?.titleSlug || platform?.title,
      consoleRegion
    );
    setActivePlatformTheme(consoleTheme);

    return () => {
      setActivePlatformTheme(null);
    };
  }, [platform?.titleSlug, platform?.title, consoleRegion]);

  const monitored = platform?.monitored ?? false;
  const isRaSupported = isPlatformRetroAchievementsSupported(
    platform?.titleSlug || platform?.title
  );

  const {
    isFetching: isGamesFetching,
    isFetched: isGamesFetched,
    error: gamesError,
    data,
    refetch: refetchGames,
  } = useGames({ platformId });

  const { hasGames, hasMonitoredGames } = useMemo(() => {
    return {
      hasGames: data.length > 0,
      hasMonitoredGames: data.some((e) => e.monitored),
    };
  }, [data]);

  const {
    isFetching: isRomFilesFetching,
    isFetched: isRomFilesFetched,
    error: romFilesError,
    hasRomFiles,
    refetch: refetchRomFiles,
  } = useRomFiles({ platformId });

  const { data: commands } = useCommands();

  const {
    isRefreshing,
    isRenaming,
    isSearching,
    isSearchingCollection,
    isVerifyingIntegrity,
    isConvertingCompression,
  } = useMemo(() => {
    const platformRefreshingCommand = findCommand(commands, {
      name: CommandNames.RefreshPlatform,
    });

    const isPlatformRefreshingCommandExecuting = isCommandExecuting(
      platformRefreshingCommand
    );

    const allPlatformsRefreshing =
      isPlatformRefreshingCommandExecuting &&
      platformRefreshingCommand &&
      (!('platformIds' in platformRefreshingCommand.body) ||
        platformRefreshingCommand.body.platformIds.length === 0);

    const isPlatformRefreshing =
      isPlatformRefreshingCommandExecuting &&
      platformRefreshingCommand &&
      'platformIds' in platformRefreshingCommand.body &&
      platformRefreshingCommand.body.platformIds.includes(platformId);

    const isSearchingExecuting = isCommandExecuting(
      findCommand(commands, {
        name: CommandNames.PlatformSearch,
        platformId,
      })
    );

    const isSearchingCollectionExecuting = isCommandExecuting(
      findCommand(commands, {
        name: CommandNames.PlatformCollectionSearch,
        platformId,
      })
    );

    const isRenamingFiles = isCommandExecuting(
      findCommand(commands, {
        name: CommandNames.RenameFiles,
        platformId,
      })
    );

    const isRenamingPlatformCommand = findCommand(commands, {
      name: CommandNames.RenamePlatform,
    });

    const isRenamingPlatform =
      isCommandExecuting(isRenamingPlatformCommand) &&
      isRenamingPlatformCommand &&
      'platformIds' in isRenamingPlatformCommand.body &&
      isRenamingPlatformCommand.body.platformIds.includes(platformId);

    const isVerifyingIntegrityExecuting = isCommandExecuting(
      findCommand(commands, {
        name: CommandNames.LibraryIntegrityCheck,
        platformId,
      })
    );

    const isConvertingCompressionExecuting = isCommandExecuting(
      findCommand(commands, {
        name: CommandNames.ConvertPlatformCompression,
        platformId,
      })
    );

    return {
      isRefreshing: Boolean(isPlatformRefreshing || allPlatformsRefreshing),
      isRenaming: Boolean(isRenamingFiles || isRenamingPlatform),
      isSearching: isSearchingExecuting,
      isSearchingCollection: isSearchingCollectionExecuting,
      isVerifyingIntegrity: isVerifyingIntegrityExecuting,
      isConvertingCompression: isConvertingCompressionExecuting,
    };
  }, [platformId, commands]);

  const { nextPlatform, previousPlatform } = useMemo(() => {
    const sortedPlatforms = [...allPlatforms].sort(sortByProp('sortTitle'));
    const platformIndex = sortedPlatforms.findIndex(
      (item) => item.id === platformId
    );

    if (platformIndex === -1) {
      return {
        nextPlatform: undefined,
        previousPlatform: undefined,
      };
    }

    const next = sortedPlatforms[platformIndex + 1] ?? sortedPlatforms[0];
    const previous =
      sortedPlatforms[platformIndex - 1] ??
      sortedPlatforms[sortedPlatforms.length - 1];

    return {
      nextPlatform: {
        title: next.title,
        titleSlug: next.titleSlug,
      },
      previousPlatform: {
        title: previous.title,
        titleSlug: previous.titleSlug,
      },
    };
  }, [platformId, allPlatforms]);

  const [isOrganizeModalOpen, setIsOrganizeModalOpen] = useState(false);
  const [isManageGamesOpen, setIsManageGamesOpen] = useState(false);
  const [isEditPlatformModalOpen, setIsEditPlatformModalOpen] = useState(false);
  const [isDeletePlatformModalOpen, setIsDeletePlatformModalOpen] =
    useState(false);
  const [isOverviewExpanded, setIsOverviewExpanded] = useState(false);
  const [
    isCollectionInteractiveSearchModalOpen,
    setIsCollectionInteractiveSearchModalOpen,
  ] = useState(false);
  const [isPlatformHistoryModalOpen, setIsPlatformHistoryModalOpen] =
    useState(false);
  const [isLibraryTriageOpen, setIsLibraryTriageOpen] = useState(false);
  const [isRetroAchievementsModalOpen, setIsRetroAchievementsModalOpen] =
    useState(false);
  const [isMonitorOptionsModalOpen, setIsMonitorOptionsModalOpen] =
    useState(false);
  const [quickSearchQuery, setQuickSearchQuery] = useState('');
  const [quickFilter, setQuickFilter] = useState<PlatformQuickFilter>('all');
  const [viewMode, setViewMode] = useState<PlatformViewMode>('table');
  const [expandedState, setExpandedState] = useState<ExpandedState>({
    allExpanded: false,
    allCollapsed: true,
    seasons: {},
  });

  useEffect(() => {
    setQuickSearchQuery('');
    setQuickFilter('all');
  }, [platformId]);

  const handleToggleOverview = useCallback(() => {
    setIsOverviewExpanded((value) => !value);
  }, []);

  const { data: triageSummary } = useApiQuery<LibraryTriageScanResult>({
    path: `/platforms/${platformId}/triage?includeIgnored=false`,
    queryOptions: {
      enabled: platformId > 0,
      staleTime: 60_000,
      refetchOnWindowFocus: false,
      retry: false,
    },
  });

  const triageCount = triageSummary?.totalUnmappedCount ?? 0;
  const triageHasCorrupt = (triageSummary?.corruptCount ?? 0) > 0;

  const unverifiedRomFileIds = useMemo(() => {
    const ids = new Set<number>();

    triageSummary?.items?.forEach((item) => {
      if (item.romFileId) {
        const cat =
          typeof item.category === 'string'
            ? item.category.trim().toLowerCase()
            : item.category;

        if (
          cat === 'unverified' ||
          cat === 'corrupt' ||
          cat === 0 ||
          cat === 3
        ) {
          ids.add(item.romFileId);
        }
      }
    });

    return ids;
  }, [triageSummary]);

  const expandAllRegionsForFilter = useCallback(() => {
    if (!platform?.seasons?.length) {
      return;
    }

    setExpandedState((prev) => {
      if (prev.allExpanded) {
        return prev;
      }

      const nextRegions: Record<number | string, boolean> = {
        ...prev.seasons,
      };

      platform.seasons.forEach((region) => {
        nextRegions[region.regionNumber] = true;
      });

      return {
        allExpanded: true,
        allCollapsed: false,
        seasons: nextRegions,
      };
    });
  }, [platform?.seasons]);

  const handleQuickSearchChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      const nextValue = event.target.value;
      setQuickSearchQuery(nextValue);

      if (nextValue.trim().length > 0 && expandedState.allCollapsed) {
        expandAllRegionsForFilter();
      }
    },
    [expandedState.allCollapsed, expandAllRegionsForFilter]
  );

  const handleClearQuickSearch = useCallback(() => {
    setQuickSearchQuery('');
  }, []);

  const handleQuickFilterSelect = useCallback(
    (nextFilter: PlatformQuickFilter) => {
      setQuickFilter(nextFilter);

      if (nextFilter !== 'all' && expandedState.allCollapsed) {
        expandAllRegionsForFilter();
      }
    },
    [expandedState.allCollapsed, expandAllRegionsForFilter]
  );

  const storedRegionOrder = useAddPlatformOption('regionOrder');
  const mediaSettings = useMediaManagementSettingsValues();
  const hiddenRegionSet = useMemo(
    () => new Set(parseHiddenRegions(mediaSettings?.hiddenRegions)),
    [mediaSettings?.hiddenRegions]
  );
  const orderedRegionIds = useMemo(
    () => normalizeRegionOrder(storedRegionOrder),
    [storedRegionOrder]
  );
  const wasRefreshing = usePrevious(isRefreshing);
  const wasRenaming = usePrevious(isRenaming);

  const alternateTitles = useMemo(() => {
    if (!platform) {
      return [];
    }

    return filterAlternateTitles(platform.alternateTitles, platform.title);
  }, [platform]);

  const handleOrganizePress = useCallback(() => {
    setIsOrganizeModalOpen(true);
  }, []);

  const handleOrganizeModalClose = useCallback(() => {
    setIsOrganizeModalOpen(false);
  }, []);

  const handleManageGamesPress = useCallback(() => {
    setIsManageGamesOpen(true);
  }, []);

  const handleLibraryTriagePress = useCallback(() => {
    setIsLibraryTriageOpen(true);
  }, []);

  const handleLibraryTriageClose = useCallback(() => {
    setIsLibraryTriageOpen(false);
  }, []);

  const handleManageGamesModalClose = useCallback(() => {
    setIsManageGamesOpen(false);
  }, []);

  const handleEditPlatformPress = useCallback(() => {
    setIsEditPlatformModalOpen(true);
  }, []);

  const handleEditPlatformModalClose = useCallback(() => {
    setIsEditPlatformModalOpen(false);
  }, []);

  const handleDeletePlatformPress = useCallback(() => {
    setIsEditPlatformModalOpen(false);
    setIsDeletePlatformModalOpen(true);
  }, []);

  const handleDeletePlatformModalClose = useCallback(() => {
    setIsDeletePlatformModalOpen(false);
  }, []);

  const handlePlatformHistoryPress = useCallback(() => {
    setIsPlatformHistoryModalOpen(true);
  }, []);

  const handlePlatformHistoryModalClose = useCallback(() => {
    setIsPlatformHistoryModalOpen(false);
  }, []);

  const handleRetroAchievementsPress = useCallback(() => {
    setIsRetroAchievementsModalOpen(true);
  }, []);

  const handleRetroAchievementsModalClose = useCallback(() => {
    setIsRetroAchievementsModalOpen(false);
  }, []);

  const handleMonitorOptionsPress = useCallback(() => {
    setIsMonitorOptionsModalOpen(true);
  }, []);

  const handleMonitorOptionsClose = useCallback(() => {
    setIsMonitorOptionsModalOpen(false);
  }, []);

  const handleExpandAllPress = useCallback(() => {
    const expandAll = !expandedState.allExpanded;

    const nextRegions = Object.keys(expandedState.seasons).reduce<
      Record<number | string, boolean>
    >((acc, item) => {
      acc[item] = expandAll;
      return acc;
    }, {});

    setExpandedState({
      allExpanded: expandAll,
      allCollapsed: !expandAll,
      seasons: nextRegions,
    });
  }, [expandedState]);

  const handleExpandPress = useCallback(
    (regionNumber: number, isExpanded: boolean) => {
      setExpandedState((state) => {
        const { allExpanded, allCollapsed } = state;

        const convertedState = {
          allSelected: allExpanded,
          allUnselected: allCollapsed,
          selectedState: state.seasons,
          lastToggled: null,
        };

        const newState = toggleSelected(
          convertedState,
          [],
          regionNumber,
          isExpanded,
          false
        );

        return {
          allExpanded: newState.allSelected,
          allCollapsed: newState.allUnselected,
          seasons: newState.selectedState,
        };
      });
    },
    []
  );

  const handleMonitorToggle = useCallback(() => {
    togglePlatformMonitored({
      monitored: !monitored,
    });
  }, [togglePlatformMonitored, monitored]);

  const handleRefreshPress = useCallback(() => {
    executeCommand({
      name: CommandNames.RefreshPlatform,
      platformId,
    });
  }, [platformId, executeCommand]);

  const handleVerifyIntegrityPress = useCallback(() => {
    executeCommand({
      name: CommandNames.LibraryIntegrityCheck,
      platformId,
    });
  }, [platformId, executeCommand]);

  const isCompressionEnabled = useMemo(() => {
    const format = String(platform?.preferredArchiveFormat ?? '')
      .trim()
      .toLowerCase();
    return !(
      format === 'none' ||
      format === 'uncompressed' ||
      format === 'disabled' ||
      format === 'false'
    );
  }, [platform?.preferredArchiveFormat]);

  const handleConvertCompressionPress = useCallback(() => {
    executeCommand({
      name: CommandNames.ConvertPlatformCompression,
      platformId,
    });
  }, [platformId, executeCommand]);

  const handleSearchPress = useCallback(() => {
    executeCommand({
      name: CommandNames.PlatformSearch,
      platformId,
    });
  }, [platformId, executeCommand]);

  const handleSearchCollectionPress = useCallback(() => {
    executeCommand({
      name: CommandNames.PlatformCollectionSearch,
      platformId,
    });
  }, [platformId, executeCommand]);

  const handleInteractiveSearchCollectionPress = useCallback(() => {
    setIsCollectionInteractiveSearchModalOpen(true);
  }, []);

  const handleCollectionInteractiveSearchModalClose = useCallback(() => {
    setIsCollectionInteractiveSearchModalOpen(false);
  }, []);

  const populate = useCallback(() => {
    refetchGames();
    refetchRomFiles();
  }, [refetchGames, refetchRomFiles]);

  useEffect(() => {
    populate();
  }, [populate]);

  useEffect(() => {
    registerPagePopulator(populate, ['seriesUpdated']);

    return () => {
      unregisterPagePopulator(populate);
    };
  }, [populate]);

  useEffect(() => {
    if ((!isRefreshing && wasRefreshing) || (!isRenaming && wasRenaming)) {
      populate();
    }
  }, [isRefreshing, wasRefreshing, isRenaming, wasRenaming, populate]);

  const overviewRef = useRef<HTMLParagraphElement>(null);
  const [isOverviewClamped, setIsOverviewClamped] = useState(false);

  useLayoutEffect(() => {
    const element = overviewRef.current;

    if (!element) {
      return;
    }

    const compute = () =>
      setIsOverviewClamped(
        !isOverviewExpanded && element.scrollHeight > element.clientHeight
      );

    compute();

    const observer = new ResizeObserver(compute);
    observer.observe(element);

    return () => observer.disconnect();
  }, [platform?.overview, isOverviewExpanded]);

  if (!platform) {
    return null;
  }

  const {
    title,
    titleSlug,
    path,
    statistics = {} as Statistics,
    overview,
    seasons: regions,
  } = platform;

  const { gameCount = 0 } = statistics;
  const isDiscBased = isDiscBasedPlatform(titleSlug, title);
  const isFetching = isGamesFetching || isRomFilesFetching;
  const isPopulated = isGamesFetched && isRomFilesFetched;

  return (
    <PlatformDetailsProvider platformId={platformId}>
      <PageContent title={title}>
        <PlatformDetailsToolbar
          monitored={monitored}
          hasGames={hasGames}
          hasMonitoredGames={hasMonitoredGames}
          hasRomFiles={hasRomFiles}
          isDiscBased={isDiscBased}
          isSearching={isSearching}
          isSearchingCollection={isSearchingCollection}
          isRefreshing={isRefreshing}
          isVerifyingIntegrity={isVerifyingIntegrity}
          isConvertingCompression={isConvertingCompression}
          isCompressionEnabled={isCompressionEnabled}
          triageCount={triageCount}
          triageHasCorrupt={triageHasCorrupt}
          allExpanded={expandedState.allExpanded}
          allCollapsed={expandedState.allCollapsed}
          onSearchPress={handleSearchPress}
          onSearchCollectionPress={handleSearchCollectionPress}
          onInteractiveSearchCollectionPress={
            handleInteractiveSearchCollectionPress
          }
          onRefreshPress={handleRefreshPress}
          onVerifyIntegrityPress={handleVerifyIntegrityPress}
          onConvertCompressionPress={handleConvertCompressionPress}
          onOrganizePress={handleOrganizePress}
          onLibraryTriagePress={handleLibraryTriagePress}
          onManageGamesPress={handleManageGamesPress}
          onHistoryPress={handlePlatformHistoryPress}
          onMonitorOptionsPress={handleMonitorOptionsPress}
          onEditPlatformPress={handleEditPlatformPress}
          onDeletePlatformPress={handleDeletePlatformPress}
          onExpandAllPress={handleExpandAllPress}
        />

        <PageContentBody innerClassName={styles.innerContentBody}>
          <PlatformDetailsHero
            platformId={platformId}
            platform={platform}
            alternateTitles={alternateTitles}
            previousPlatform={previousPlatform}
            nextPlatform={nextPlatform}
            monitored={monitored}
            isTogglingMonitored={isTogglingPlatformMonitored}
            isRaSupported={isRaSupported}
            onMonitorToggle={handleMonitorToggle}
            onRetroAchievementsPress={handleRetroAchievementsPress}
          />

          <div className={styles.contentContainer}>
            {overview ? (
              <section className={styles.overviewSection}>
                <div className={styles.overviewFrame} aria-hidden="true">
                  <span className={styles.overviewLabel}>
                    {translate('Overview')}
                  </span>
                </div>

                <p
                  ref={overviewRef}
                  className={classNames(
                    styles.overview,
                    !isOverviewExpanded && styles.overviewClamped
                  )}
                >
                  {overview}
                </p>

                {isOverviewClamped || isOverviewExpanded ? (
                  <Link
                    className={styles.overviewToggle}
                    onPress={handleToggleOverview}
                  >
                    {isOverviewExpanded ? translate('Less') : translate('More')}
                  </Link>
                ) : null}
              </section>
            ) : null}

            {!isPopulated && !gamesError && !romFilesError ? (
              <LoadingIndicator />
            ) : null}

            {!isFetching && gamesError ? (
              <Alert kind={kinds.DANGER}>{translate('GamesLoadError')}</Alert>
            ) : null}

            {!isFetching && romFilesError ? (
              <Alert kind={kinds.DANGER}>
                {translate('RomFilesLoadError')}
              </Alert>
            ) : null}

            {isPopulated && !!regions.length ? (
              <div>
                <PlatformFilterBar
                  quickSearchQuery={quickSearchQuery}
                  quickFilter={quickFilter}
                  viewMode={viewMode}
                  onQuickSearchChange={handleQuickSearchChange}
                  onClearQuickSearch={handleClearQuickSearch}
                  onQuickFilterSelect={handleQuickFilterSelect}
                  onViewModeChange={setViewMode}
                />

                {orderedRegionIds.map((regionId) => {
                  if (hiddenRegionSet.has(regionId)) {
                    return null;
                  }

                  if (regionId === -1) {
                    return (
                      <PlatformBiosSection
                        key="bios"
                        platformSlug={titleSlug}
                      />
                    );
                  }

                  const region = regions.find(
                    (r) => r.regionNumber === regionId
                  );

                  if (
                    !region ||
                    (region.statistics &&
                      region.statistics.totalGameCount === 0)
                  ) {
                    return null;
                  }

                  return (
                    <PlatformDetailsRegion
                      key={region.regionNumber}
                      platformId={platformId}
                      {...region}
                      isExpanded={expandedState.seasons[region.regionNumber]}
                      searchQuery={quickSearchQuery}
                      quickFilter={quickFilter}
                      viewMode={viewMode}
                      unverifiedRomFileIds={unverifiedRomFileIds}
                      onExpandPress={handleExpandPress}
                    />
                  );
                })}
                {regions
                  .filter(
                    (r) =>
                      !orderedRegionIds.includes(r.regionNumber) &&
                      !hiddenRegionSet.has(r.regionNumber) &&
                      !(r.regionNumber === 99 && hiddenRegionSet.has(-1)) &&
                      (!r.statistics || r.statistics.totalGameCount > 0)
                  )
                  .map((region) => (
                    <PlatformDetailsRegion
                      key={region.regionNumber}
                      platformId={platformId}
                      {...region}
                      isExpanded={expandedState.seasons[region.regionNumber]}
                      searchQuery={quickSearchQuery}
                      quickFilter={quickFilter}
                      viewMode={viewMode}
                      unverifiedRomFileIds={unverifiedRomFileIds}
                      onExpandPress={handleExpandPress}
                    />
                  ))}
              </div>
            ) : null}

            {isPopulated && !regions.length ? (
              <Alert kind={kinds.WARNING}>
                {translate('NoGameInformation')}
              </Alert>
            ) : null}
          </div>

          <OrganizePreviewModal
            isOpen={isOrganizeModalOpen}
            platformId={platformId}
            onModalClose={handleOrganizeModalClose}
          />

          <InteractiveImportModal
            isOpen={isManageGamesOpen}
            platformId={platformId}
            title={title}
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
            isOpen={isPlatformHistoryModalOpen}
            platformId={platformId}
            onModalClose={handlePlatformHistoryModalClose}
          />

          <EditPlatformModal
            isOpen={isEditPlatformModalOpen}
            platformId={platformId}
            onModalClose={handleEditPlatformModalClose}
            onDeletePlatformPress={handleDeletePlatformPress}
          />

          <DeletePlatformModal
            isOpen={isDeletePlatformModalOpen}
            platformId={platformId}
            onModalClose={handleDeletePlatformModalClose}
          />

          <MonitoringOptionsModal
            isOpen={isMonitorOptionsModalOpen}
            platformId={platformId}
            onModalClose={handleMonitorOptionsClose}
          />

          <LibraryTriageDrawer
            isOpen={isLibraryTriageOpen}
            platformId={platformId}
            platformTitle={title}
            onModalClose={handleLibraryTriageClose}
          />

          <RetroAchievementsShowcaseModal
            isOpen={isRetroAchievementsModalOpen}
            gameTitle={title}
            platformTitle={title}
            onModalClose={handleRetroAchievementsModalClose}
          />

          <RegionInteractiveSearchModal
            isOpen={isCollectionInteractiveSearchModalOpen}
            gameCount={gameCount}
            platformId={platformId}
            regionNumber={null}
            onModalClose={handleCollectionInteractiveSearchModalClose}
          />
        </PageContentBody>
      </PageContent>
    </PlatformDetailsProvider>
  );
}

export default PlatformDetails;
