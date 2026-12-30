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
import HeartRating from 'Components/HeartRating';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Menu from 'Components/Menu/Menu';
import MenuContent from 'Components/Menu/MenuContent';
import MenuItem from 'Components/Menu/MenuItem';
import ToolbarMenuButton from 'Components/Menu/ToolbarMenuButton';
import MetadataAttribution from 'Components/MetadataAttribution';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import { OverflowDivider } from 'Components/Page/Toolbar/Overflow';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSeparator from 'Components/Page/Toolbar/PageToolbarSeparator';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Popover from 'Components/Tooltip/Popover';
import Tooltip from 'Components/Tooltip/Tooltip';
import useGames from 'Game/useGames';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import usePrevious from 'Helpers/Hooks/usePrevious';
import {
  resolveConsoleThemeFromSlug,
  setActivePlatformTheme,
} from 'Helpers/Hooks/useTheme';
import {
  align,
  icons,
  kinds,
  sizes,
  sortDirections,
  tooltipPositions,
} from 'Helpers/Props';
import InteractiveImportModal from 'InteractiveImport/InteractiveImportModal';
import OrganizePreviewModal from 'Organize/OrganizePreviewModal';
import DeletePlatformModal from 'Platform/Delete/DeletePlatformModal';
import EditPlatformModal from 'Platform/Edit/EditPlatformModal';
import PlatformHistoryModal from 'Platform/History/PlatformHistoryModal';
import MonitoringOptionsModal from 'Platform/MonitoringOptions/MonitoringOptionsModal';
import { Statistics } from 'Platform/Platform';
import PlatformGenres from 'Platform/PlatformGenres';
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
import formatBytes from 'Utilities/Number/formatBytes';
import {
  registerPagePopulator,
  unregisterPagePopulator,
} from 'Utilities/pagePopulator';
import filterAlternateTitles from 'Utilities/Platform/filterAlternateTitles';
import translate from 'Utilities/String/translate';
import toggleSelected from 'Utilities/Table/toggleSelected';
import { isPlatformRetroAchievementsSupported } from './gameAchievementsHelper';
import SeriesAlternateTitles from './PlatformAlternateTitles';
import PlatformBiosSection from './PlatformBiosSection';
import PlatformDetailsLinks from './PlatformDetailsLinks';
import LibraryTriageDrawer, {
  LibraryTriageScanResult,
} from './LibraryTriageDrawer';
import PlatformDetailsPath from './PlatformDetailsPath';
import PlatformDetailsProvider from './PlatformDetailsProvider';
import PlatformDetailsSeason, {
  PlatformQuickFilter,
  PlatformViewMode,
} from './PlatformDetailsRegion';
import SeriesProgressLabel from './PlatformProgressLabel';
import SeriesTags from './PlatformTags';
import RetroAchievementsShowcaseModal from './RetroAchievementsShowcaseModal';
import styles from './PlatformDetails.module.css';

import {
  ExpandedState,
  getConsoleArtUrl,
  getFanartUrl,
  getRunningYears,
  isDiscBasedPlatform,
  normalizeContentUrl,
} from './platformDetailsUtils';

interface PlatformDetailsProps {
  platformId: number;
}

function PlatformDetails({ platformId }: PlatformDetailsProps) {
  const executeCommand = useExecuteCommand();

  const series = useSingleSeries(platformId);
  const { toggleSeriesMonitored, isTogglingSeriesMonitored } =
    useToggleSeriesMonitored(platformId);
  const { data: allSeries } = usePlatform();
  const uiSettings = useUiSettingsValues();
  const consoleRegion = uiSettings?.consoleRegion;

  useLayoutEffect(() => {
    const consoleTheme = resolveConsoleThemeFromSlug(
      series?.titleSlug || series?.title,
      consoleRegion
    );
    setActivePlatformTheme(consoleTheme);

    return () => {
      setActivePlatformTheme(null);
    };
  }, [series?.titleSlug, series?.title, consoleRegion]);

  const monitored = series?.monitored ?? false;
  const isRaSupported = isPlatformRetroAchievementsSupported(
    series?.titleSlug || series?.title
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
  } =
    useMemo(() => {
      const seriesRefreshingCommand = findCommand(commands, {
        name: CommandNames.RefreshPlatform,
      });

      const isSeriesRefreshingCommandExecuting = isCommandExecuting(
        seriesRefreshingCommand
      );

      const allSeriesRefreshing =
        isSeriesRefreshingCommandExecuting &&
        seriesRefreshingCommand &&
        (!('platformIds' in seriesRefreshingCommand.body) ||
          seriesRefreshingCommand.body.platformIds.length === 0);

      const isSeriesRefreshing =
        isSeriesRefreshingCommandExecuting &&
        seriesRefreshingCommand &&
        'platformIds' in seriesRefreshingCommand.body &&
        seriesRefreshingCommand.body.platformIds.includes(platformId);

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

      const isRenamingSeriesCommand = findCommand(commands, {
        name: CommandNames.RenamePlatform,
      });

      const isRenamingSeries =
        isCommandExecuting(isRenamingSeriesCommand) &&
        isRenamingSeriesCommand &&
        'platformIds' in isRenamingSeriesCommand.body &&
        isRenamingSeriesCommand.body.platformIds.includes(platformId);

      const isVerifyingIntegrity = isCommandExecuting(
        findCommand(commands, {
          name: CommandNames.LibraryIntegrityCheck,
          platformId: platformId,
        })
      );

      const isConvertingCompression = isCommandExecuting(
        findCommand(commands, {
          name: CommandNames.ConvertPlatformCompression,
          platformId: platformId,
        })
      );

      return {
        isRefreshing: isSeriesRefreshing || allSeriesRefreshing,
        isRenaming: isRenamingFiles || isRenamingSeries,
        isSearching: isSearchingExecuting,
        isSearchingCollection: isSearchingCollectionExecuting,
        isVerifyingIntegrity,
        isConvertingCompression,
      };
    }, [platformId, commands]);

  const { nextSeries, previousSeries } = useMemo(() => {
    const sortedSeries = [...allSeries].sort(sortByProp('sortTitle'));
    const platformIndex = sortedSeries.findIndex(
      (series) => series.id === platformId
    );

    if (platformIndex === -1) {
      return {
        nextSeries: undefined,
        previousSeries: undefined,
      };
    }

    const nextSeries = sortedSeries[platformIndex + 1] ?? sortedSeries[0];
    const previousSeries =
      sortedSeries[platformIndex - 1] ?? sortedSeries[sortedSeries.length - 1];

    return {
      nextSeries: {
        title: nextSeries.title,
        titleSlug: nextSeries.titleSlug,
      },
      previousSeries: {
        title: previousSeries.title,
        titleSlug: previousSeries.titleSlug,
      },
    };
  }, [platformId, allSeries]);

  const [isOrganizeModalOpen, setIsOrganizeModalOpen] = useState(false);
  const [isManageGamesOpen, setIsManageGamesOpen] = useState(false);
  const [isEditPlatformModalOpen, setIsEditPlatformModalOpen] = useState(false);
  const [isDeletePlatformModalOpen, setIsDeletePlatformModalOpen] =
    useState(false);
  const [isOverviewExpanded, setIsOverviewExpanded] = useState(false);
  const [consoleArtStage, setConsoleArtStage] = useState(0);

  useEffect(() => {
    setConsoleArtStage(0);
  }, [platformId, series?.titleSlug]);

  const handleConsoleArtError = useCallback(() => {
    setConsoleArtStage((stage) => stage + 1);
  }, []);
  const [
    isCollectionInteractiveSearchModalOpen,
    setIsCollectionInteractiveSearchModalOpen,
  ] = useState(false);

  const handleToggleOverview = useCallback(() => {
    setIsOverviewExpanded((value) => !value);
  }, []);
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
    if (!series?.seasons?.length) {
      return;
    }

    setExpandedState((prev) => {
      if (prev.allExpanded) {
        return prev;
      }

      const nextSeasons: Record<number | string, boolean> = {
        ...prev.seasons,
      };

      series.seasons.forEach((season) => {
        nextSeasons[season.regionNumber] = true;
      });

      return {
        allExpanded: true,
        allCollapsed: false,
        seasons: nextSeasons,
      };
    });
  }, [series?.seasons]);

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
    if (!series) {
      return [];
    }

    return filterAlternateTitles(series.alternateTitles, series.title);
  }, [series]);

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

  const handleSeriesHistoryPress = useCallback(() => {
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

    const newSeasons = Object.keys(expandedState.seasons).reduce<
      Record<number | string, boolean>
    >((acc, item) => {
      acc[item] = expandAll;
      return acc;
    }, {});

    setExpandedState({
      allExpanded: expandAll,
      allCollapsed: !expandAll,
      seasons: newSeasons,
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
    toggleSeriesMonitored({
      monitored: !monitored,
    });
  }, [toggleSeriesMonitored, monitored]);

  const handleRefreshPress = useCallback(() => {
    executeCommand({
      name: CommandNames.RefreshPlatform,
      platformId,
    });
  }, [platformId, executeCommand]);

  const handleVerifyIntegrityPress = useCallback(() => {
    executeCommand({
      name: CommandNames.LibraryIntegrityCheck,
      platformId: platformId,
    });
  }, [platformId, executeCommand]);

  const isCompressionEnabled = useMemo(() => {
    const format = String(series?.preferredArchiveFormat ?? '').trim().toLowerCase();
    return !(
      format === 'none' ||
      format === 'uncompressed' ||
      format === 'disabled' ||
      format === 'false'
    );
  }, [series?.preferredArchiveFormat]);

  const handleConvertCompressionPress = useCallback(() => {
    executeCommand({
      name: CommandNames.ConvertPlatformCompression,
      platformId: platformId,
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
  }, [series?.overview, isOverviewExpanded]);

  let expandIcon = icons.EXPAND_INDETERMINATE;

  if (expandedState.allExpanded) {
    expandIcon = icons.COLLAPSE;
  } else if (expandedState.allCollapsed) {
    expandIcon = icons.EXPAND;
  }

  if (!series) {
    return null;
  }

  const {
    catalogId,
    title,
    titleSlug,
    ratings,
    path,
    pendingPath,
    statistics = {} as Statistics,
    overview,
    images,
    seasons,
    genres,
    tags,
    year,
    collectionStrategy,
    revisionPreference,
    pinnedVersion,
    verificationDatabases,
    verificationMethods,
  } = series;

  const {
    gameCount = 0,
    romFileCount = 0,
    totalGameCount = 0,
    sizeOnDisk = 0,
  } = statistics;

  const runningYears = getRunningYears(year);
  const isDiscBased = isDiscBasedPlatform(titleSlug, title);

  let romFilesCountMessage = translate('PlatformDetailsNoRomFiles');

  if (romFileCount === 1) {
    romFilesCountMessage = translate('PlatformDetailsOneRomFile');
  } else if (romFileCount > 1) {
    romFilesCountMessage = translate('PlatformDetailsCountRomFiles', {
      romFileCount,
    });
  }

  const fanartUrl = getFanartUrl(images);
  const primaryConsoleArtUrl = getConsoleArtUrl(images, titleSlug);
  const slugFallbackConsoleArtUrl = titleSlug
    ? normalizeContentUrl(
        `/Content/Images/Consoles/${titleSlug.toLowerCase()}.png`
      )
    : undefined;

  let consoleArtUrl = primaryConsoleArtUrl;

  if (consoleArtStage === 1) {
    consoleArtUrl =
      slugFallbackConsoleArtUrl &&
      slugFallbackConsoleArtUrl !== primaryConsoleArtUrl
        ? slugFallbackConsoleArtUrl
        : undefined;
  } else if (consoleArtStage >= 2) {
    consoleArtUrl = undefined;
  }

  let collectionStrategyLabel = '1G1R';

  if (
    collectionStrategy === 1 ||
    String(collectionStrategy) === 'preservationist'
  ) {
    collectionStrategyLabel = 'Completionist';
  } else if (
    collectionStrategy === 2 ||
    String(collectionStrategy) === 'oneGamePerRegionPerConsole'
  ) {
    collectionStrategyLabel = '1G1R Multi-Region';
  }

  let revisionPreferenceLabel = ' (Latest Rev)';

  if (pinnedVersion) {
    revisionPreferenceLabel = ` (Pinned: ${pinnedVersion})`;
  } else if (collectionStrategyLabel === 'Completionist') {
    revisionPreferenceLabel = '';
  } else if (
    revisionPreference === 1 ||
    String(revisionPreference) === 'initialRelease'
  ) {
    revisionPreferenceLabel = ' (Original Release)';
  }

  const isFetching = isGamesFetching || isRomFilesFetching;
  const isPopulated = isGamesFetched && isRomFilesFetched;

  return (
    <PlatformDetailsProvider platformId={platformId}>
      <PageContent title={title}>
        <PageToolbar>
          <ToolbarItem id="search" priority={1} groupId="left-a">
            <Menu alignMenu="left">
              <ToolbarMenuButton
                iconName={icons.SEARCH}
                text={translate('Search')}
                isDisabled={!monitored || !hasGames}
                showIndicator={isSearching || isSearchingCollection}
              />
              <MenuContent>
                <MenuItem
                  isDisabled={
                    !monitored || !hasMonitoredGames || !hasGames || isSearching
                  }
                  title={
                    hasMonitoredGames
                      ? undefined
                      : translate('NoMonitoredGames')
                  }
                  onPress={handleSearchPress}
                >
                  <Icon
                    className={styles.actionMenuIcon}
                    name={isSearching ? icons.SPINNER : icons.SEARCH}
                    isSpinning={isSearching}
                    size={14}
                  />
                  {translate('SearchMonitored')}
                </MenuItem>
                {isDiscBased ? null : (
                  <>
                    <MenuItem
                      isDisabled={
                        !monitored || !hasGames || isSearchingCollection
                      }
                      title={translate('SearchForCollectionHelpText')}
                      onPress={handleSearchCollectionPress}
                    >
                      <Icon
                        className={styles.actionMenuIcon}
                        name={
                          isSearchingCollection ? icons.SPINNER : icons.SEARCH
                        }
                        isSpinning={isSearchingCollection}
                        size={14}
                      />
                      {translate('SearchForCollection')}
                    </MenuItem>
                    <MenuItem
                      isDisabled={!monitored || !hasGames}
                      title={translate(
                        'InteractiveSearchForCollectionHelpText'
                      )}
                      onPress={handleInteractiveSearchCollectionPress}
                    >
                      <Icon
                        className={styles.actionMenuIcon}
                        name={icons.INTERACTIVE}
                        size={14}
                      />
                      {translate('InteractiveSearch')}
                    </MenuItem>
                  </>
                )}
              </MenuContent>
            </Menu>
          </ToolbarItem>

          <ToolbarItem
            id="refresh"
            priority={1}
            groupId="left-a"
            label={translate('RefreshAndScan')}
            iconName={icons.REFRESH}
            spinningName={icons.REFRESH}
            title={translate('RefreshAndScanTooltip')}
            isSpinning={isRefreshing}
            onPress={handleRefreshPress}
          />

          <ToolbarItem id="library-tools" priority={2} groupId="left-a">
            <Menu alignMenu={align.LEFT}>
              <ToolbarMenuButton
                iconName={icons.SETTINGS}
                text={
                  triageCount > 0
                    ? `Library Tools (${triageCount})`
                    : 'Library Tools'
                }
                showIndicator={triageCount > 0}
              />
              <MenuContent>
                <MenuItem
                  isDisabled={isVerifyingIntegrity}
                  onPress={handleVerifyIntegrityPress}
                >
                  <Icon name={icons.CHECK} size={13} /> Verify Integrity
                </MenuItem>
                <MenuItem
                  isDisabled={isConvertingCompression}
                  onPress={handleConvertCompressionPress}
                >
                  <Icon name={icons.BACKUP} size={13} />{' '}
                  {isCompressionEnabled
                    ? 'Compress Library'
                    : 'Decompress Library'}
                </MenuItem>
                <MenuItem
                  isDisabled={!hasRomFiles}
                  onPress={handleOrganizePress}
                >
                  <Icon name={icons.ORGANIZE} size={13} />{' '}
                  {translate('PreviewRename')}
                </MenuItem>
                <MenuItem onPress={handleLibraryTriagePress}>
                  <Icon name={icons.WARNING} size={13} /> Library Triage
                  {triageCount > 0 ? (
                    <Label
                      className={styles.triageBadge}
                      kind={triageHasCorrupt ? kinds.DANGER : kinds.WARNING}
                      size={sizes.SMALL}
                    >
                      {triageCount}
                    </Label>
                  ) : null}
                </MenuItem>
              </MenuContent>
            </Menu>
          </ToolbarItem>

          <OverflowDivider groupId="left-a">
            <PageToolbarSeparator />
          </OverflowDivider>

          <ToolbarItem
            id="manage-games"
            priority={1}
            groupId="left-b"
            label={translate('ManageGames')}
            iconName={icons.EPISODE_FILE}
            onPress={handleManageGamesPress}
          />

          <ToolbarItem
            id="history"
            priority={1}
            groupId="left-b"
            label={translate('History')}
            iconName={icons.HISTORY}
            isDisabled={!hasGames}
            onPress={handleSeriesHistoryPress}
          />

          <OverflowDivider groupId="left-b">
            <PageToolbarSeparator />
          </OverflowDivider>

          <ToolbarItem
            id="game-monitoring"
            priority={1}
            groupId="left-c"
            label={translate('GameMonitoring')}
            iconName={icons.MONITORED}
            onPress={handleMonitorOptionsPress}
          />

          <ToolbarItem
            id="edit"
            priority={1}
            groupId="left-c"
            label={translate('Edit')}
            iconName={icons.EDIT}
            onPress={handleEditPlatformPress}
          />

          <ToolbarItem
            id="delete"
            priority={1}
            groupId="left-c"
            label={translate('Delete')}
            iconName={icons.DELETE}
            onPress={handleDeletePlatformPress}
          />

          <PageToolbarSpacer />

          <ToolbarItem
            id="expand-all"
            priority={2}
            groupId="right"
            label={
              expandedState.allExpanded
                ? translate('CollapseAll')
                : translate('ExpandAll')
            }
            iconName={expandIcon}
            onPress={handleExpandAllPress}
          />
        </PageToolbar>

        <PageContentBody innerClassName={styles.innerContentBody}>
          <div className={styles.header}>
            <div
              className={styles.backdrop}
              style={
                fanartUrl ? { backgroundImage: `url(${fanartUrl})` } : undefined
              }
            >
              {consoleArtUrl ? (
                <img
                  className={styles.consoleArtBackground}
                  src={consoleArtUrl}
                  alt=""
                  aria-hidden="true"
                  onError={handleConsoleArtError}
                />
              ) : null}

              <div className={styles.backdropOverlay} />
            </div>

            <div className={styles.headerContent}>
              <div className={styles.info}>
                <div className={styles.titleRow}>
                  <div className={styles.titleContainer}>
                    <div className={styles.title}>{title}</div>

                    {alternateTitles.length ? (
                      <div className={styles.alternateTitlesIconContainer}>
                        <Popover
                          anchor={
                            <Icon name={icons.ALTERNATE_TITLES} size={18} />
                          }
                          title={translate('AlternateTitles')}
                          body={
                            <SeriesAlternateTitles
                              alternateTitles={alternateTitles}
                            />
                          }
                          position={tooltipPositions.BOTTOM}
                        />
                      </div>
                    ) : null}
                  </div>

                  <div className={styles.seriesNavigationButtons}>
                    {previousSeries ? (
                      <IconButton
                        className={styles.seriesNavigationButton}
                        name={icons.ARROW_LEFT}
                        size={24}
                        title={translate('PlatformDetailsGoTo', {
                          title: previousSeries.title,
                        })}
                        aria-label={translate('PlatformDetailsGoTo', {
                          title: previousSeries.title,
                        })}
                        to={`/platforms/${previousSeries.titleSlug}`}
                      />
                    ) : null}

                    {nextSeries ? (
                      <IconButton
                        className={styles.seriesNavigationButton}
                        name={icons.ARROW_RIGHT}
                        size={24}
                        title={translate('PlatformDetailsGoTo', {
                          title: nextSeries.title,
                        })}
                        aria-label={translate('PlatformDetailsGoTo', {
                          title: nextSeries.title,
                        })}
                        to={`/platforms/${nextSeries.titleSlug}`}
                      />
                    ) : null}
                  </div>
                </div>

                <div className={styles.details}>
                  {ratings.value ? (
                    <HeartRating
                      rating={ratings.value}
                      votes={ratings.votes}
                      iconSize={14}
                    />
                  ) : null}

                  {genres.length ? (
                    <PlatformGenres className={styles.genres} genres={genres} />
                  ) : null}

                  {runningYears ? <span>{runningYears}</span> : null}
                </div>

                <div className={styles.detailsChips}>
                  <div className={styles.chipsRow}>
                    <Link
                      className={styles.monitoredToggle}
                      isDisabled={isTogglingSeriesMonitored}
                      aria-pressed={monitored}
                      onPress={handleMonitorToggle}
                    >
                      <Label
                        className={styles.detailsLabel}
                        size={sizes.LARGE}
                        icon={icons.MONITORED}
                        iconFilled={monitored}
                        interactive={true}
                      >
                        <span className={styles.monitoredText}>
                          {monitored
                            ? translate('Monitored')
                            : translate('Unmonitored')}
                        </span>
                      </Label>
                    </Link>

                    <Tooltip
                      anchor={
                        <Label
                          className={styles.detailsLabel}
                          size={sizes.LARGE}
                          icon={icons.EXTERNAL_LINK}
                          interactive={true}
                        >
                          <span className={styles.links}>
                            {translate('Links')}
                          </span>
                        </Label>
                      }
                      contentRole="dialog"
                      tooltip={
                        <PlatformDetailsLinks
                          catalogId={catalogId}
                          platformTitleOrSlug={
                            series?.titleSlug || series?.title
                          }
                        />
                      }
                      kind={kinds.DEFAULT}
                      position={tooltipPositions.BOTTOM}
                    />

                    {tags.length ? (
                      <Tooltip
                        anchor={
                          <Label
                            className={styles.detailsLabel}
                            size={sizes.LARGE}
                            icon={icons.TAGS}
                            interactive={true}
                          >
                            <span className={styles.tags}>
                              {translate('Tags')}
                            </span>
                          </Label>
                        }
                        tooltip={<SeriesTags platformId={platformId} />}
                        kind={kinds.DEFAULT}
                        position={tooltipPositions.BOTTOM}
                      />
                    ) : null}
                  </div>

                  <div className={styles.chipsRow}>
                    <SeriesProgressLabel
                      className={styles.seriesProgressLabel}
                      platformId={platformId}
                      monitored={monitored}
                      gameCount={gameCount}
                      romFileCount={romFileCount}
                      totalGameCount={totalGameCount}
                    />

                    <Tooltip
                      accessibleLabel={translate('SizeOnDisk')}
                      anchor={
                        <Label
                          className={styles.detailsLabel}
                          size={sizes.LARGE}
                          icon={icons.DRIVE}
                        >
                          <span className={styles.sizeOnDisk}>
                            {formatBytes(sizeOnDisk)}
                          </span>
                        </Label>
                      }
                      tooltip={<span>{romFilesCountMessage}</span>}
                      kind={kinds.DEFAULT}
                      position={tooltipPositions.BOTTOM}
                    />

                    {isRaSupported ? (
                      <Link onPress={handleRetroAchievementsPress}>
                        <Label
                          className={styles.detailsLabel}
                          title={translate('RetroAchievements')}
                          size={sizes.LARGE}
                          icon={icons.SCORE}
                          interactive={true}
                        >
                          <span>RA Ready</span>
                        </Label>
                      </Link>
                    ) : null}

                    <Label
                      className={styles.detailsLabel}
                      title={translate('Collection Strategy')}
                      size={sizes.LARGE}
                      icon={icons.ORGANIZE}
                    >
                      <span>
                        {collectionStrategyLabel}
                        {revisionPreferenceLabel}
                      </span>
                    </Label>
                  </div>
                </div>

                <div className={styles.heroFooter}>
                  <PlatformDetailsPath path={path} pendingPath={pendingPath} />

                  <MetadataAttribution
                    verificationDatabases={verificationDatabases}
                    verificationMethods={verificationMethods}
                  />
                </div>
              </div>
            </div>
          </div>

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

            {isPopulated && !!seasons.length ? (
              <div>
                <div className={styles.quickFilterBar}>
                  <div className={styles.quickSearchWrapper}>
                    <Icon
                      className={styles.quickSearchIcon}
                      name={icons.SEARCH}
                      size={14}
                    />
                    <input
                      type="text"
                      className={styles.quickSearchInput}
                      placeholder="Filter games by title..."
                      aria-label="Filter games by title"
                      value={quickSearchQuery}
                      onChange={handleQuickSearchChange}
                    />
                    {quickSearchQuery ? (
                      <button
                        type="button"
                        className={styles.quickSearchClear}
                        title="Clear search"
                        aria-label="Clear search"
                        onClick={handleClearQuickSearch}
                      >
                        <Icon name={icons.CLOSE} size={12} />
                      </button>
                    ) : null}
                  </div>

                  <div
                    className={styles.quickFilterPills}
                    role="group"
                    aria-label="Quick game filters"
                  >
                    {(
                      [
                        ['all', 'All'],
                        ['owned', 'Owned'],
                        ['missing', 'Missing'],
                        ['verified', 'Verified'],
                        ['retroAchievements', 'RetroAchievements'],
                        ['retailOnly', 'Retail Only'],
                      ] as [PlatformQuickFilter, string][]
                    ).map(([key, label]) => (
                      <button
                        key={key}
                        type="button"
                        className={classNames(
                          styles.filterPill,
                          quickFilter === key && styles.filterPillActive
                        )}
                        aria-pressed={quickFilter === key}
                        onClick={() => handleQuickFilterSelect(key)}
                      >
                        {label}
                      </button>
                    ))}
                  </div>

                  <div
                    className={styles.viewModeToggle}
                    role="group"
                    aria-label="View mode"
                  >
                    <button
                      type="button"
                      className={classNames(
                        styles.viewModeButton,
                        viewMode === 'table' && styles.viewModeButtonActive
                      )}
                      title="Table View"
                      aria-label="Table View"
                      aria-pressed={viewMode === 'table'}
                      onClick={() => setViewMode('table')}
                    >
                      <Icon name={icons.TABLE} size={14} />
                      <span>Table</span>
                    </button>
                    <button
                      type="button"
                      className={classNames(
                        styles.viewModeButton,
                        viewMode === 'grid' && styles.viewModeButtonActive
                      )}
                      title="Box-Art Grid View"
                      aria-label="Box-Art Grid View"
                      aria-pressed={viewMode === 'grid'}
                      onClick={() => setViewMode('grid')}
                    >
                      <Icon name={icons.POSTER} size={14} />
                      <span>Grid</span>
                    </button>
                  </div>
                </div>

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

                  const season = seasons.find(
                    (s) => s.regionNumber === regionId
                  );

                  if (
                    !season ||
                    (season.statistics &&
                      season.statistics.totalGameCount === 0)
                  ) {
                    return null;
                  }

                  return (
                    <PlatformDetailsSeason
                      key={season.regionNumber}
                      platformId={platformId}
                      {...season}
                      isExpanded={expandedState.seasons[season.regionNumber]}
                      searchQuery={quickSearchQuery}
                      quickFilter={quickFilter}
                      viewMode={viewMode}
                      unverifiedRomFileIds={unverifiedRomFileIds}
                      onExpandPress={handleExpandPress}
                    />
                  );
                })}
                {seasons
                  .filter(
                    (s) =>
                      !orderedRegionIds.includes(s.regionNumber) &&
                      !hiddenRegionSet.has(s.regionNumber) &&
                      !(s.regionNumber === 99 && hiddenRegionSet.has(-1)) &&
                      (!s.statistics || s.statistics.totalGameCount > 0)
                  )
                  .map((season) => (
                    <PlatformDetailsSeason
                      key={season.regionNumber}
                      platformId={platformId}
                      {...season}
                      isExpanded={expandedState.seasons[season.regionNumber]}
                      searchQuery={quickSearchQuery}
                      quickFilter={quickFilter}
                      viewMode={viewMode}
                      unverifiedRomFileIds={unverifiedRomFileIds}
                      onExpandPress={handleExpandPress}
                    />
                  ))}
              </div>
            ) : null}

            {isPopulated && !seasons.length ? (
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
