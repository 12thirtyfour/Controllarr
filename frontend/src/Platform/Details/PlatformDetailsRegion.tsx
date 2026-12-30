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
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import Menu from 'Components/Menu/Menu';
import MenuButton from 'Components/Menu/MenuButton';
import MenuContent from 'Components/Menu/MenuContent';
import MenuItem from 'Components/Menu/MenuItem';
import MonitorToggleButton from 'Components/MonitorToggleButton';
import SpinnerIcon from 'Components/SpinnerIcon';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import Popover from 'Components/Tooltip/Popover';
import Game from 'Game/Game';
import {
  setGameOptions,
  setGameSort,
  useGameOptions,
} from 'Game/gameOptionsStore';
import { getQueryKey, useToggleGamesMonitored } from 'Game/useGame';
import { useRegionGames } from 'Game/useGames';
import usePrevious from 'Helpers/Hooks/usePrevious';
import { align, icons, sortDirections, tooltipPositions } from 'Helpers/Props';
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
import formatSeason from 'Region/formatRegion';
import { TableOptionsChangePayload } from 'typings/Table';
import { findCommand, isCommandExecuting } from 'Utilities/Command';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import getToggledRange from 'Utilities/Table/getToggledRange';
import {
  getGameAchievementSummary,
  isPlatformRetroAchievementsSupported,
  useRetroAchievementsLibraryVersion,
} from './gameAchievementsHelper';
import GameGridCard from './GameGridCard';
import GameRow from './GameRow';
import RegionInfo from './RegionInfo';
import RegionProgressLabel from './RegionProgressLabel';
import styles from './PlatformDetailsRegion.module.css';

import {
  compareGroupedRegionEntries,
  compareVersions,
  extractOverviewParens,
  getSeasonStatistics,
  hasDiscTag,
  isEncryptedLabel,
  isPatchUpdateLabel,
  isPreReleaseLabel,
  isUpdateLabel,
  normalizeGroupKey,
  parseBaseGameAndVersion,
  parseCleanVersion,
  parseDiscNumber,
  parseMagazineBaseAndIssue,
} from './platformRegionGrouping';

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

interface PlatformDetailsSeasonProps {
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
}: PlatformDetailsSeasonProps) {
  const executeCommand = useExecuteCommand();
  const series = useSingleSeries(platformId)!;
  const {
    monitored: seriesMonitored,
    path,
    titleSlug,
    collectionStrategy = 0,
    revisionPreference = 0,
  } = series;
  const platformTitle = series?.title;
  const { data: items } = useRegionGames(platformId, regionNumber);

  const { columns, sortKey, sortDirection } = useGameOptions();

  const isRaSupported = isPlatformRetroAchievementsSupported(
    titleSlug || platformTitle
  );
  const raLibraryVersion = useRetroAchievementsLibraryVersion(
    titleSlug || platformTitle
  );

  const normalizedSearch = searchQuery.trim().toLowerCase();
  const hasActiveFilter = Boolean(normalizedSearch) || quickFilter !== 'all';

  const filteredItems = useMemo(() => {
    if (!hasActiveFilter) {
      return items;
    }

    return items.filter((item) => {
      if (normalizedSearch && !item.title.toLowerCase().includes(normalizedSearch)) {
        return false;
      }

      if (quickFilter === 'owned') {
        return Boolean(item.hasFile || item.romFileId);
      }

      if (quickFilter === 'missing') {
        return !item.hasFile && !item.romFileId;
      }

      if (quickFilter === 'verified') {
        if (!item.hasFile && !item.romFileId) {
          return false;
        }

        if (item.romFileId && unverifiedRomFileIds?.has(item.romFileId)) {
          return false;
        }

        return true;
      }

      if (quickFilter === 'retroAchievements') {
        if (!isRaSupported) {
          return false;
        }

        const summary = getGameAchievementSummary(
          item.title,
          item.regionNumber,
          raLibraryVersion,
          titleSlug || platformTitle
        );

        return summary.tier !== 'none' && summary.total > 0;
      }

      if (quickFilter === 'retailOnly') {
        const { versionLabel } =
          regionNumber === 8
            ? parseMagazineBaseAndIssue(item)
            : parseBaseGameAndVersion(item);

        return (
          !isPreReleaseLabel(versionLabel, item.title, item.overview) &&
          !isUpdateLabel(versionLabel, item.title)
        );
      }

      return true;
    });
  }, [
    hasActiveFilter,
    items,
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

  const { isTogglingSeasonMonitored, toggleSeasonMonitored } =
    useToggleSeasonMonitored(platformId);

  const { isToggling, togglingGameIds, toggleGamesMonitored } =
    useToggleGamesMonitored(getQueryKey('games')!);

  const { sizeOnDisk = 0 } = statistics;

  const {
    gameCount,
    romFileCount,
    totalGameCount,
    monitoredGameCount,
    hasMonitoredGames,
  } = getSeasonStatistics(items);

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
  const hasSetInitalExpand = useRef(false);

  const seasonNumberTitle =
    formatSeason(regionNumber, false, titleSlug) ??
    translate('RegionNumberToken', { regionNumber: regionNumber });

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

    const groupsMap = new Map<
      string,
      { item: Game; versionLabel: string; baseTitle: string }[]
    >();

    filteredItems.forEach((item) => {
      const { baseTitle, versionLabel } =
        regionNumber === 8
          ? parseMagazineBaseAndIssue(item)
          : parseBaseGameAndVersion(item);
      const key = normalizeGroupKey(baseTitle);
      const existing = groupsMap.get(key);

      if (existing) {
        existing.push({ item, versionLabel, baseTitle });
      } else {
        groupsMap.set(key, [{ item, versionLabel, baseTitle }]);
      }
    });

    const rows: {
      item: Game;
      versionLabel: string;
      isAlternateGroup: boolean;
      alternateVersionCount: number;
      alternateType: 'versions' | 'discs' | 'both' | 'updates';
      isGroupExpanded: boolean;
      groupKey: string;
    }[] = [];

    const ARTICLE_REGEX = /^(?:the|a|an)\s+/i;
    const sortedGroups = Array.from(groupsMap.entries()).sort(
      ([keyA, entriesA], [keyB, entriesB]) => {
        const titleA = entriesA[0]?.baseTitle || keyA;
        const titleB = entriesB[0]?.baseTitle || keyB;
        const normA = normalizeGroupKey(titleA.replace(ARTICLE_REGEX, ''));
        const normB = normalizeGroupKey(titleB.replace(ARTICLE_REGEX, ''));
        return normA.localeCompare(normB);
      }
    );

    let groupIndex = 0;
    sortedGroups.forEach(([groupKey, rawEntries]) => {
      const isAlternateGroup = groupIndex % 2 === 1;
      groupIndex++;

      const uniqueEntries: typeof rawEntries = [];
      const seenEntryKeys = new Set<string>();
      rawEntries.forEach((entry) => {
        const cleanVer = parseCleanVersion(entry.versionLabel);
        const disc = parseDiscNumber(entry.versionLabel, entry.item.title);
        const isUpdateOrDlc = isUpdateLabel(
          entry.versionLabel,
          entry.item.title
        );
        const entryKey = isUpdateOrDlc
          ? `upd:${entry.versionLabel.toLowerCase()}:${disc}`
          : `${cleanVer}:${disc}:${isEncryptedLabel(entry.versionLabel)}`;

        if (seenEntryKeys.add(entryKey)) {
          uniqueEntries.push(entry);
        } else if (entry.item.monitored || entry.item.romFileId) {
          const existingIdx = uniqueEntries.findIndex((e) => {
            const eVer = parseCleanVersion(e.versionLabel);
            const eDisc = parseDiscNumber(e.versionLabel, e.item.title);
            const eIsUpdateOrDlc = isUpdateLabel(e.versionLabel, e.item.title);
            const eKey = eIsUpdateOrDlc
              ? `upd:${e.versionLabel.toLowerCase()}:${eDisc}`
              : `${eVer}:${eDisc}:${isEncryptedLabel(e.versionLabel)}`;
            return eKey === entryKey;
          });

          if (existingIdx >= 0) {
            uniqueEntries[existingIdx] = entry;
          }
        }
      });

      // Most recent retail releases/issues first, then encrypted retail, updates/DLC, demos, betas, and protos at the bottom
      const isMagazineRegion = regionNumber === 8;
      const entries = [...uniqueEntries].sort((a, b) =>
        compareGroupedRegionEntries(a, b, isMagazineRegion)
      );

      const retailEntries =
        regionNumber === 8
          ? entries
          : entries.filter(
              (e) =>
                !isPreReleaseLabel(
                  e.versionLabel,
                  e.item.title,
                  e.item.overview
                )
            );

      // Demos, Protos, Betas, and Samples are never considered for 1G1R at all
      if (!isCompletionist && regionNumber !== 8 && retailEntries.length === 0) {
        return;
      }

      let effectiveEntries = entries;

      if (!isCompletionist && regionNumber !== 8) {
        const patchUpdateEntries = entries.filter((e) =>
          isPatchUpdateLabel(e.versionLabel, e.item.title)
        );
        const dlcEntries = entries.filter(
          (e) =>
            isUpdateLabel(e.versionLabel, e.item.title) &&
            !isPatchUpdateLabel(e.versionLabel, e.item.title)
        );
        const baseEntries = entries.filter(
          (e) => !isUpdateLabel(e.versionLabel, e.item.title)
        );

        let preferredBaseDiscs: typeof entries = [];

        if (baseEntries.length > 0) {
          const retailBase = baseEntries.filter(
            (e) => !isPreReleaseLabel(e.versionLabel)
          );
          const basePool = retailBase.length > 0 ? retailBase : baseEntries;
          const unencryptedBase = basePool.filter(
            (e) => !isEncryptedLabel(e.versionLabel)
          );
          const activePool =
            unencryptedBase.length > 0 ? unencryptedBase : basePool;

          const versionMap = new Map<string, typeof entries>();
          activePool.forEach((e) => {
            const ver = parseCleanVersion(e.versionLabel);
            const list = versionMap.get(ver) || [];
            list.push(e);
            versionMap.set(ver, list);
          });

          const sortedVersions = Array.from(versionMap.keys()).sort((a, b) =>
            preferOriginalRelease
              ? compareVersions(a, b)
              : compareVersions(b, a)
          );

          const preferredVerKey = sortedVersions[0];
          preferredBaseDiscs = preferredVerKey
            ? (versionMap.get(preferredVerKey) || []).sort((a, b) => {
                const aDisc = parseDiscNumber(a.versionLabel, a.item.title);
                const bDisc = parseDiscNumber(b.versionLabel, b.item.title);
                return aDisc - bDisc;
              })
            : [];
        }

        let preferredUpdates: typeof entries = [];

        if (patchUpdateEntries.length > 0) {
          const sortedUpdates = [...patchUpdateEntries].sort((a, b) => {
            const aVer = parseCleanVersion(a.versionLabel);
            const bVer = parseCleanVersion(b.versionLabel);
            return preferOriginalRelease
              ? compareVersions(aVer, bVer)
              : compareVersions(bVer, aVer);
          });
          preferredUpdates = [sortedUpdates[0]];
        }

        let preferredDlcs: typeof entries = [];

        if (dlcEntries.length > 0) {
          const monitoredDlcs = dlcEntries.filter(
            (e) => e.item.monitored || e.item.romFileId
          );

          preferredDlcs = monitoredDlcs.length > 0 ? monitoredDlcs : dlcEntries;
        }

        effectiveEntries = [
          ...preferredBaseDiscs,
          ...preferredUpdates,
          ...preferredDlcs,
        ];

        if (effectiveEntries.length === 0 && entries.length > 0) {
          effectiveEntries = [entries[0]];
        }
      }

      const discCount = effectiveEntries.filter((e) =>
        hasDiscTag(e.versionLabel, e.item.title)
      ).length;
      const isMultiDisc = discCount > 1;
      const updateEntries = effectiveEntries.filter((e) =>
        isUpdateLabel(e.versionLabel, e.item.title)
      );
      const baseEntries = effectiveEntries.filter(
        (e) => !isUpdateLabel(e.versionLabel, e.item.title)
      );
      const distinctVersionCount = new Set(
        baseEntries.map((e) => parseCleanVersion(e.versionLabel))
      ).size;
      const hasUpdates = updateEntries.length > 0;
      const isMultiVersion = distinctVersionCount > 1;

      let alternateType: 'versions' | 'discs' | 'both' | 'updates' = 'versions';

      if (hasUpdates && !isMultiVersion && !isMultiDisc) {
        alternateType = 'updates';
      } else if (hasUpdates && (isMultiVersion || isMultiDisc)) {
        alternateType = 'both';
      } else if (isMultiDisc && isMultiVersion) {
        alternateType = 'both';
      } else if (isMultiDisc) {
        alternateType = 'discs';
      } else {
        alternateType = 'versions';
      }

      const isGroupExpanded = Boolean(expandedGameGroups[groupKey]);
      const alternateVersionCount =
        effectiveEntries.length > 1 ? effectiveEntries.length - 1 : 0;

      if (isGroupExpanded) {
        const labelCounts = new Map<string, number>();
        effectiveEntries.forEach((entry) => {
          labelCounts.set(
            entry.versionLabel,
            (labelCounts.get(entry.versionLabel) || 0) + 1
          );
        });

        const usedExpandedLabels = new Set<string>();

        effectiveEntries.forEach((entry, idx) => {
          let displayLabel = entry.versionLabel;

          if ((labelCounts.get(entry.versionLabel) || 0) > 1) {
            const ownTokens = extractOverviewParens(entry.item.overview);
            const peerTokenSets = effectiveEntries
              .filter((_, peerIdx) => peerIdx !== idx)
              .map(
                (peer) =>
                  new Set(
                    extractOverviewParens(peer.item.overview).map((t) =>
                      t.toLowerCase()
                    )
                  )
              );

            const diffToken = ownTokens.find(
              (tok) =>
                !tok.toLowerCase().startsWith('track ') &&
                tok.toLowerCase() !== 'encrypted' &&
                !displayLabel.toLowerCase().includes(tok.toLowerCase()) &&
                peerTokenSets.some((set) => !set.has(tok.toLowerCase()))
            );

            if (diffToken) {
              displayLabel =
                displayLabel === 'Retail (v1.0)'
                  ? `Retail (v1.0) • ${diffToken}`
                  : `${displayLabel} • ${diffToken}`;
            }

            if (usedExpandedLabels.has(displayLabel)) {
              let altIdx = 2;

              while (
                usedExpandedLabels.has(
                  displayLabel === 'Retail (v1.0)'
                    ? `Retail (v1.0) • Alt ${altIdx}`
                    : `${displayLabel} • Alt ${altIdx}`
                )
              ) {
                altIdx++;
              }

              displayLabel =
                displayLabel === 'Retail (v1.0)'
                  ? `Retail (v1.0) • Alt ${altIdx}`
                  : `${displayLabel} • Alt ${altIdx}`;
            }
          }

          usedExpandedLabels.add(displayLabel);

          rows.push({
            item: {
              ...entry.item,
              title: entry.baseTitle,
            },
            versionLabel: displayLabel,
            isAlternateGroup,
            alternateVersionCount: idx === 0 ? alternateVersionCount : 0,
            alternateType,
            isGroupExpanded,
            groupKey,
          });
        });
      } else {
        // Multi-disc entries must always use Disc 1 as primary
        const baseRetailEntries = effectiveEntries.filter(
          (e) => !isUpdateLabel(e.versionLabel, e.item.title)
        );
        const baseEntriesPool =
          baseRetailEntries.length > 0 ? baseRetailEntries : effectiveEntries;

        const disc1Entry = baseEntriesPool.find(
          (e) => parseDiscNumber(e.versionLabel, e.item.title) === 1
        );

        let primaryEntry = effectiveEntries[0];

        if (isMultiDisc && disc1Entry) {
          primaryEntry = disc1Entry;
        } else if (isCompletionist) {
          primaryEntry =
            disc1Entry ?? baseEntriesPool[0] ?? effectiveEntries[0];
        } else {
          const monitoredRetailEntry = baseEntriesPool.find(
            (e) =>
              e.item.monitored &&
              !isPreReleaseLabel(e.versionLabel, e.item.title, e.item.overview)
          );
          const monitoredEntry =
            monitoredRetailEntry ??
            baseEntriesPool.find((e) => e.item.monitored) ??
            effectiveEntries.find((e) => e.item.monitored);
          const nonPreReleaseBaseEntries = baseEntriesPool.filter(
            (e) =>
              !isPreReleaseLabel(e.versionLabel, e.item.title, e.item.overview)
          );
          const retailCandidatePool =
            nonPreReleaseBaseEntries.length > 0
              ? nonPreReleaseBaseEntries
              : baseEntriesPool;
          const unencryptedRetailEntries = retailCandidatePool.filter(
            (e) => !isEncryptedLabel(e.versionLabel)
          );
          const fallbackPool =
            unencryptedRetailEntries.length > 0
              ? unencryptedRetailEntries
              : retailCandidatePool;
          const fallbackRetail = fallbackPool[0] ?? effectiveEntries[0];

          primaryEntry = monitoredEntry ?? fallbackRetail;
        }

        rows.push({
          item: {
            ...primaryEntry.item,
            title: primaryEntry.baseTitle,
          },
          versionLabel: primaryEntry.versionLabel,
          isAlternateGroup,
          alternateVersionCount,
          alternateType,
          isGroupExpanded: false,
          groupKey,
        });
      }
    });

    return rows;
  }, [isExpanded, filteredItems, isCompletionist, preferOriginalRelease, expandedGameGroups, regionNumber]);

  const handleMonitorSeasonPress = useCallback(
    (value: boolean) => {
      toggleSeasonMonitored({
        regionNumber,
        monitored: value,
      });
    },
    [regionNumber, toggleSeasonMonitored]
  );

  const handleExpandPress = useCallback(() => {
    onExpandPress(regionNumber, !isExpanded);
  }, [regionNumber, isExpanded, onExpandPress]);

  const handleMonitorGamePress = useCallback(
    (gameId: number, value: boolean, { shiftKey }: { shiftKey: boolean }) => {
      const lastToggled = lastToggledGame.current;
      const gameIds = new Set([gameId]);

      if (shiftKey && lastToggled) {
        const { lower, upper } = getToggledRange(items, gameId, lastToggled);

        for (let i = lower; i < upper; i++) {
          gameIds.add(items[i].id);
        }
      }

      lastToggledGame.current = gameId;

      toggleGamesMonitored({
        gameIds: Array.from(gameIds),
        monitored: value,
      });
    },
    [items, toggleGamesMonitored]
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
    (sortKey: string, sortDirection?: SortDirection) => {
      setGameSort({
        sortKey,
        sortDirection,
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
    if (hasSetInitalExpand.current || items.length === 0) {
      return;
    }

    hasSetInitalExpand.current = true;

    onExpandPress(regionNumber, false);
  }, [items, platformId, regionNumber, onExpandPress]);

  useEffect(() => {
    if ((previousRomFileCount ?? 0) > 0 && romFileCount === 0) {
      setIsOrganizeModalOpen(false);
      setIsManageGamesOpen(false);
    }
  }, [romFileCount, previousRomFileCount]);

  const gamesContainerRef = useRef<HTMLDivElement>(null);
  const [windowRange, setWindowRange] = useState({ start: 0, end: 60 });

  useEffect(() => {
    if (!isExpanded || displayRows.length <= 50) {
      return;
    }

    const container = gamesContainerRef.current;

    if (!container) {
      return;
    }

    const getScrollParent = (
      node: HTMLElement | null
    ): HTMLElement | Window => {
      let current = node?.parentElement;

      while (current) {
        const { overflowY } = window.getComputedStyle(current);

        if (overflowY === 'auto' || overflowY === 'scroll') {
          return current;
        }

        current = current.parentElement;
      }

      return window;
    };

    const scrollParent = getScrollParent(container);

    const updateWindow = () => {
      if (!gamesContainerRef.current) {
        return;
      }

      const containerRect = gamesContainerRef.current.getBoundingClientRect();
      const parentRect =
        scrollParent instanceof HTMLElement
          ? scrollParent.getBoundingClientRect()
          : { top: 0, height: window.innerHeight };

      const offsetTop = parentRect.top - containerRect.top;
      const vHeight = parentRect.height;
      const ROW_HEIGHT = 42;
      const OVERSCAN = 25;

      const start = Math.max(0, Math.floor(offsetTop / ROW_HEIGHT) - OVERSCAN);
      const visibleCount = Math.ceil(vHeight / ROW_HEIGHT);
      const end = Math.min(
        displayRows.length,
        start + visibleCount + 2 * OVERSCAN
      );

      setWindowRange((prev) => {
        if (
          Math.abs(prev.start - start) < 6 &&
          Math.abs(prev.end - end) < 6 &&
          end <= displayRows.length
        ) {
          return prev;
        }

        return { start, end };
      });
    };

    updateWindow();

    let ticking = false;

    const handleScroll = () => {
      if (!ticking) {
        window.requestAnimationFrame(() => {
          updateWindow();
          ticking = false;
        });
        ticking = true;
      }
    };

    scrollParent.addEventListener('scroll', handleScroll, { passive: true });
    window.addEventListener('resize', handleScroll, { passive: true });

    return () => {
      scrollParent.removeEventListener('scroll', handleScroll);
      window.removeEventListener('resize', handleScroll);
    };
  }, [isExpanded, displayRows.length]);

  const isVirtual = isExpanded && displayRows.length > 50;
  const startIndex = isVirtual
    ? Math.min(windowRange.start, displayRows.length)
    : 0;
  const endIndex = isVirtual
    ? Math.min(Math.max(windowRange.end, startIndex + 1), displayRows.length)
    : displayRows.length;
  const visibleRows = isVirtual
    ? displayRows.slice(startIndex, endIndex)
    : displayRows;
  const topSpacerHeight = isVirtual ? startIndex * 42 : 0;
  const bottomSpacerHeight = isVirtual
    ? (displayRows.length - endIndex) * 42
    : 0;
  const visibleColumnCount = effectiveColumns.filter(
    (col) => col.isVisible !== false
  ).length;

  const [gridVisibleCount, setGridVisibleCount] = useState(120);

  useEffect(() => {
    setGridVisibleCount(120);
  }, [searchQuery, quickFilter, viewMode, platformId, regionNumber]);

  const handleShowMoreGrid = useCallback(() => {
    setGridVisibleCount((count) => count + 120);
  }, []);

  if (
    (items && items.length === 0) ||
    (statistics?.totalGameCount === 0 && (!items || items.length === 0)) ||
    (hasActiveFilter && filteredItems.length === 0)
  ) {
    return null;
  }

  return (
    <div className={styles.season}>
      <div className={styles.header}>
        <div className={styles.left}>
          <MonitorToggleButton
            monitored={monitored}
            isDisabled={false}
            isSaving={isTogglingSeasonMonitored}
            size={24}
            onPress={handleMonitorSeasonPress}
          />

          <div className={styles.seasonInfo}>
            <div className={styles.seasonNumber}>{seasonNumberTitle}</div>
            {title &&
            title.trim().toLowerCase() !==
              seasonNumberTitle.trim().toLowerCase() &&
            !seasonNumberTitle
              .toLowerCase()
              .includes(title.trim().toLowerCase()) &&
            !title
              .trim()
              .toLowerCase()
              .includes(seasonNumberTitle.trim().toLowerCase()) ? (
              <div className={styles.seasonTitle} title={title}>
                {title}
              </div>
            ) : null}
          </div>

          <div className={styles.seasonStats}>
            <Popover
              className={styles.gameCountTooltip}
              canFlip={true}
              anchor={
                <RegionProgressLabel
                  className={styles.seasonStatsLabel}
                  platformId={platformId}
                  regionNumber={regionNumber}
                  monitored={monitored}
                  gameCount={gameCount}
                  romFileCount={romFileCount}
                  totalGameCount={totalGameCount}
                />
              }
              title={translate('RegionInformation')}
              body={
                <div>
                  <RegionInfo
                    totalGameCount={totalGameCount}
                    monitoredGameCount={monitoredGameCount}
                    romFileCount={romFileCount}
                    sizeOnDisk={sizeOnDisk}
                  />
                </div>
              }
              position={tooltipPositions.BOTTOM}
            />

            {sizeOnDisk ? (
              <Label
                className={styles.seasonStatsLabel}
                kind="default"
                size="large"
              >
                {formatBytes(sizeOnDisk)}
              </Label>
            ) : null}
          </div>
        </div>

        <Link className={styles.expandButton} onPress={handleExpandPress}>
          <Icon
            className={styles.expandButtonIcon}
            name={isExpanded ? icons.COLLAPSE : icons.EXPAND}
            title={isExpanded ? translate('HideGames') : translate('ShowGames')}
            size={24}
          />
          {isSmallScreen ? null : <span>&nbsp;</span>}
        </Link>

        {isSmallScreen ? (
          <Menu
            className={styles.actionsMenu}
            alignMenu={align.RIGHT}
            enforceMaxHeight={false}
          >
            <MenuButton className={styles.actionsMenuButton}>
              <Icon name={icons.ACTIONS} size={22} />
            </MenuButton>

            <MenuContent className={styles.actionsMenuContent}>
              <MenuItem
                isDisabled={
                  isSearching || !hasMonitoredGames || !seriesMonitored
                }
                onPress={handleSearchPress}
              >
                <SpinnerIcon
                  className={styles.actionMenuIcon}
                  name={icons.SEARCH}
                  isSpinning={isSearching}
                />

                {translate('Search')}
              </MenuItem>

              <MenuItem
                isDisabled={!totalGameCount}
                onPress={handleInteractiveSearchPress}
              >
                <Icon
                  className={styles.actionMenuIcon}
                  name={icons.INTERACTIVE}
                />

                {translate('InteractiveSearch')}
              </MenuItem>

              <MenuItem
                isDisabled={!romFileCount}
                onPress={handleOrganizePress}
              >
                <Icon className={styles.actionMenuIcon} name={icons.ORGANIZE} />

                {translate('PreviewRename')}
              </MenuItem>

              <MenuItem
                isDisabled={!romFileCount}
                onPress={handleManageGamesPress}
              >
                <Icon
                  className={styles.actionMenuIcon}
                  name={icons.EPISODE_FILE}
                />

                {translate('ManageGames')}
              </MenuItem>

              <MenuItem
                isDisabled={!totalGameCount}
                onPress={handleHistoryPress}
              >
                <Icon className={styles.actionMenuIcon} name={icons.HISTORY} />

                {translate('History')}
              </MenuItem>
            </MenuContent>
          </Menu>
        ) : (
          <div className={styles.actions}>
            <SpinnerIconButton
              className={styles.actionButton}
              name={icons.SEARCH}
              title={
                hasMonitoredGames && seriesMonitored
                  ? translate('SearchForMonitoredGamesRegion')
                  : translate('NoMonitoredGamesRegion')
              }
              size={20}
              isSpinning={isSearching}
              isDisabled={isSearching || !hasMonitoredGames || !seriesMonitored}
              onPress={handleSearchPress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.INTERACTIVE}
              title={translate('InteractiveSearchRegion')}
              aria-label={translate('InteractiveSearchRegion')}
              size={20}
              isDisabled={!totalGameCount}
              onPress={handleInteractiveSearchPress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.ORGANIZE}
              title={translate('PreviewRenameRegion')}
              aria-label={translate('PreviewRenameRegion')}
              size={20}
              isDisabled={!romFileCount}
              onPress={handleOrganizePress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.EPISODE_FILE}
              title={translate('ManageGamesRegion')}
              aria-label={translate('ManageGamesRegion')}
              size={20}
              isDisabled={!romFileCount}
              onPress={handleManageGamesPress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.HISTORY}
              title={translate('HistoryRegion')}
              aria-label={translate('HistoryRegion')}
              size={20}
              isDisabled={!totalGameCount}
              onPress={handleHistoryPress}
            />
          </div>
        )}
      </div>

      <div>
        {isExpanded ? (
          <div ref={gamesContainerRef} className={styles.games}>
            {displayRows.length ? (
              viewMode === 'grid' ? (
                <>
                  <div className={styles.gameGrid}>
                    {displayRows.slice(0, gridVisibleCount).map((row) => (
                      <GameGridCard
                        key={row.item.id}
                        game={row.item}
                        platformId={platformId}
                        versionLabel={row.versionLabel}
                      />
                    ))}
                  </div>

                  {displayRows.length > gridVisibleCount ? (
                    <div className={styles.gridShowMoreContainer}>
                      <button
                        type="button"
                        className={styles.gridShowMoreButton}
                        onClick={handleShowMoreGrid}
                      >
                        Show more ({displayRows.length - gridVisibleCount} remaining)
                      </button>
                    </div>
                  ) : null}
                </>
              ) : (
                <Table
                  columns={effectiveColumns}
                  sortKey={sortKey}
                  sortDirection={sortDirection}
                  onSortPress={handleSortPress}
                  onTableOptionChange={handleTableOptionChange}
                >
                  <TableBody>
                    {topSpacerHeight > 0 ? (
                      <tr style={{ height: `${topSpacerHeight}px` }}>
                        <td
                          colSpan={visibleColumnCount}
                          style={{
                            padding: 0,
                            border: 'none',
                            height: `${topSpacerHeight}px`,
                          }}
                        />
                      </tr>
                    ) : null}

                    {visibleRows.map((row) => {
                      const {
                        item,
                        versionLabel,
                        isAlternateGroup,
                        alternateVersionCount,
                        alternateType,
                        isGroupExpanded,
                        groupKey,
                      } = row;

                      return (
                        <GameRow
                          key={item.id}
                          columns={effectiveColumns}
                          {...item}
                          romVersionLabel={versionLabel}
                          isAlternateGroup={isAlternateGroup}
                          alternateVersionCount={alternateVersionCount}
                          alternateType={alternateType}
                          isGroupExpanded={isGroupExpanded}
                          groupKey={groupKey}
                          isSaving={
                            isToggling && togglingGameIds.includes(item.id)
                          }
                          onToggleGroupExpand={toggleGroupExpand}
                          onMonitorGamePress={handleMonitorGamePress}
                        />
                      );
                    })}

                    {bottomSpacerHeight > 0 ? (
                      <tr style={{ height: `${bottomSpacerHeight}px` }}>
                        <td
                          colSpan={visibleColumnCount}
                          style={{
                            padding: 0,
                            border: 'none',
                            height: `${bottomSpacerHeight}px`,
                          }}
                        />
                      </tr>
                    ) : null}
                  </TableBody>
                </Table>
              )
            ) : (
              <div className={styles.noGames}>
                {translate('NoGamesInThisRegion')}
              </div>
            )}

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
        title={seasonNumberTitle}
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
