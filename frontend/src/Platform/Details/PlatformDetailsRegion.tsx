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
import { isPlatformRetroAchievementsSupported } from './gameAchievementsHelper';
import GameRow from './GameRow';
import RegionInfo from './RegionInfo';
import RegionProgressLabel from './RegionProgressLabel';
import styles from './PlatformDetailsRegion.module.css';

function isPreReleaseLabel(label: string, title?: string, overview?: string) {
  if (
    /\b(proto|prototype|beta|demo|sample|preview|trial)\b/i.test(label || '')
  ) {
    return true;
  }

  if (
    /[([]\s*(?:proto|prototype|beta|demo|sample|preview|trial)\b[^)\]]*[\])]/i.test(
      title || ''
    ) ||
    /\b(demo|beta|proto|prototype)\s*$/i.test(title || '')
  ) {
    return true;
  }

  return /\(\s*(?:proto|prototype|beta|demo|sample|preview|trial)\b[^)]*\)/i.test(
    overview || ''
  );
}

function isEncryptedLabel(label: string) {
  return /\bencrypted\b/i.test(label);
}

function isUpdateLabel(label?: string, title?: string): boolean {
  const str = `${label || ''} ${title || ''}`;
  return /\b(title\s+update|update|patch|dlc|upd|add-?on|addon|unlock\s+key|season\s+pass|additional\s+content|downloadable\s+content)\b|\bTU\s*#?\s*\d+\b/i.test(
    str
  );
}

function isPatchUpdateLabel(label?: string, title?: string): boolean {
  const str = `${label || ''} ${title || ''}`;
  return /\b(title\s+update|update|patch|upd)\b|\bTU\s*#?\s*\d+\b/i.test(str);
}

function getRevisionScore(label: string): number {
  const stripped = (label || '')
    .replace(/\b(?:disc|disk|side)\s*[A-Z0-9]+(?:\s*of\s*\d+)?\b/gi, '')
    .replace(/•/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
  const normalized = stripped.toLowerCase();

  if (
    !normalized ||
    normalized === 'retail (v1.0)' ||
    normalized === 'retail' ||
    normalized === 'v1.0' ||
    normalized === 'v1.00' ||
    normalized === 'v1.0.0' ||
    normalized === 'version 1.0' ||
    /^prg0$/i.test(normalized)
  ) {
    return 1_000_000;
  }

  const issueMatch = stripped.match(
    /^issue\s+#?(?<num>\d+)(?:\.(?<subnum>\d+))?/i
  );

  if (issueMatch?.groups?.num) {
    const num = parseInt(issueMatch.groups.num);
    const subnum = issueMatch.groups.subnum
      ? parseInt(issueMatch.groups.subnum)
      : 0;

    return 1_000_000 + num * 10_000 + subnum * 100;
  }

  const verMatch = stripped.match(
    /(?:^|[\s(,])(?:version\s+|v)(?<major>\d+)(?:\.(?<minor>\d+)(?:\.(?<patch>\d+))?)?/i
  );

  if (verMatch?.groups?.major) {
    const major = parseInt(verMatch.groups.major);
    const minorRaw = verMatch.groups.minor;
    const minorWeight = minorRaw
      ? Math.round(parseFloat(`0.${minorRaw}`) * 1_000_000)
      : 0;
    const patchWeight = verMatch.groups.patch
      ? parseInt(verMatch.groups.patch) * 100
      : 0;

    return major * 1_000_000 + minorWeight + patchWeight;
  }

  const tuMatch = stripped.match(
    /(?:title\s+update|update|patch|dlc|tu)\s*#?\s*v?(?<major>\d+)(?:\.(?<minor>\d+))?/i
  );

  if (tuMatch?.groups?.major) {
    const major = parseInt(tuMatch.groups.major);
    const minorWeight = tuMatch.groups.minor
      ? Math.round(parseFloat(`0.${tuMatch.groups.minor}`) * 10_000)
      : 0;

    return major * 1_000_000 + minorWeight;
  }

  const revNumMatch = stripped.match(
    /\brev\.?\s*(?<num>\d+)(?:\.(?<subnum>\d+))?/i
  );

  if (revNumMatch?.groups?.num) {
    const num = parseInt(revNumMatch.groups.num);
    const subnum = revNumMatch.groups.subnum
      ? parseInt(revNumMatch.groups.subnum)
      : 0;

    return 1_000_000 + num * 10_000 + subnum * 100;
  }

  const revLetterMatch = stripped.match(/\brev\.?\s*(?<letter>[a-z])\b/i);

  if (revLetterMatch?.groups?.letter) {
    const idx =
      revLetterMatch.groups.letter.toUpperCase().charCodeAt(0) -
      'A'.charCodeAt(0) +
      1;

    return 1_000_000 + idx * 10_000;
  }

  const prgMatch = stripped.match(/\bprg\s*(?<num>\d+)\b/i);

  if (prgMatch?.groups?.num) {
    return 1_000_000 + parseInt(prgMatch.groups.num) * 10_000;
  }

  const altMatch = stripped.match(/\balt(?:\s*(?<num>\d+))?\b/i);

  if (altMatch) {
    const altNum = altMatch.groups?.num ? parseInt(altMatch.groups.num) : 1;

    return 999_900 - altNum;
  }

  return 1_000_000;
}

function compareVersions(a: string, b: string): number {
  const scoreA = getRevisionScore(a);
  const scoreB = getRevisionScore(b);

  if (scoreA !== scoreB) {
    return scoreA - scoreB;
  }

  return a.localeCompare(b, undefined, { numeric: true, sensitivity: 'base' });
}

function normalizeBaseVersionLabel(label: string): string {
  const trimmed = (label || '').trim();

  if (
    !trimmed ||
    /^retail(?:\s*\(v1\.0+\))?$/i.test(trimmed) ||
    /^v?1\.0+(?:\.0+)?$/i.test(trimmed) ||
    /^version\s*1\.0+(?:\.0+)?$/i.test(trimmed)
  ) {
    return 'Retail (v1.0)';
  }

  return trimmed;
}

function extractDiscTag(text?: string): string | null {
  const match = (text || '').match(
    /\((?<disc>(?:Disc\s*\d+(?:\s*of\s*\d+)?|Disk\s*[A-Z0-9]+(?:\s*of\s*\d+)?|Side\s*[A-Z0-9]+(?:\s*of\s*\d+)?))\)/i
  );

  return match?.groups?.disc?.trim() || null;
}

function parseDiscNumber(versionLabel: string, title?: string): number {
  const match =
    (versionLabel || '').match(/\b(?:disc|disk|side)\s*(?<num>[A-Z0-9]+)\b/i) ||
    (title || '').match(/\b(?:disc|disk|side)\s*(?<num>[A-Z0-9]+)\b/i);

  if (!match?.groups?.num) {
    return 1;
  }

  const raw = match.groups.num.trim();
  const parsed = parseInt(raw);

  if (!Number.isNaN(parsed)) {
    return parsed;
  }

  if (raw.length === 1 && /[A-Za-z]/.test(raw)) {
    return raw.toUpperCase().charCodeAt(0) - 'A'.charCodeAt(0) + 1;
  }

  return 1;
}

function hasDiscTag(versionLabel: string, title?: string): boolean {
  const discRegex = /\b(?:disc|disk|side)\s*[A-Z0-9]+\b/i;

  return discRegex.test(versionLabel || '') || discRegex.test(title || '');
}

function parseCleanVersion(versionLabel: string): string {
  const clean = (versionLabel || '')
    .replace(/\b(?:disc|disk|side)\s*[A-Z0-9]+(?:\s*of\s*\d+)?\b/gi, '')
    .replace(/•/g, ' ')
    .replace(/\s+/g, ' ')
    .replace(/^[\s,-]+|[\s,-]+$/g, '')
    .trim();

  return normalizeBaseVersionLabel(clean);
}

function extractOverviewParens(overview?: string): string[] {
  const tokens: string[] = [];
  const regex = /\(([^()]+)\)/g;
  let match = regex.exec(overview || '');

  while (match) {
    const val = match[1].trim();

    if (val) {
      tokens.push(val);
    }

    match = regex.exec(overview || '');
  }

  return tokens;
}

function normalizeGroupKey(title: string): string {
  return (title || '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[\s\-_:]+/g, ' ')
    .trim()
    .toLowerCase();
}

function parseMagazineBaseAndIssue(item: Game) {
  let rawTitle = (item.title ?? '').trim();
  const extractedDisc = extractDiscTag(rawTitle);

  if (extractedDisc) {
    rawTitle = rawTitle
      .replace(
        /\s*\((?:Disc\s*\d+(?:\s*of\s*\d+)?|Disk\s*[A-Z0-9]+(?:\s*of\s*\d+)?|Side\s*[A-Z0-9]+(?:\s*of\s*\d+)?)\)/gi,
        ''
      )
      .trim();
  }

  let cleaned = rawTitle.replace(/\s*(?:\([^()]*\)|\[[^[\]]*\])\s*$/g, '').trim();
  while (/\s*(?:\([^()]*\)|\[[^[\]]*\])\s*$/.test(cleaned)) {
    cleaned = cleaned.replace(/\s*(?:\([^()]*\)|\[[^[\]]*\])\s*$/g, '').trim();
  }

  const withDisc = (issueLabel: string) =>
    extractedDisc && !hasDiscTag(issueLabel)
      ? `${issueLabel} • ${extractedDisc}`
      : issueLabel;

  const famitsuWave = cleaned.match(
    /^Famitsu\s+Wave(?:\s+DVD)?(?:\s*[-:,–—]\s*|\s+)(?<rest>.+)$/i
  );

  if (famitsuWave?.groups?.rest) {
    const rest = famitsuWave.groups.rest
      .trim()
      .replace(/^(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?/i, '')
      .replace(/^[\s\-:,–—]+|[\s\-:,–—]+$/g, '');
    return {
      baseTitle: 'Famitsu Wave',
      versionLabel: withDisc(rest ? `Issue ${rest}` : 'Issue'),
    };
  }

  const volIssue = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Vol(?:ume)?\.?\s*(?<vol>[A-Za-z0-9]+(?:\.\d+)?))(?:\s*[-:,–—]\s*|\s+)(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?(?<issue>[A-Za-z0-9]+(?:\.[A-Za-z0-9]+)?)(?:\s*[-:,–—]\s*(?<date>(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\s+\d{4}))?/i
  );

  if (volIssue?.groups?.base && volIssue?.groups?.issue) {
    const baseTitle = volIssue.groups.base.replace(/[\s\-:,–—]+$/g, '').trim();
    const vol = volIssue.groups.vol.trim();
    const iss = volIssue.groups.issue.trim();
    const date = volIssue.groups.date?.trim();
    const label = date
      ? `Issue ${iss} (Vol. ${vol}, ${date})`
      : `Issue ${iss} (Vol. ${vol})`;
    return { baseTitle, versionLabel: withDisc(label) };
  }

  const explicitIssue = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Issue|Iss\.?|No\.?|Number|Nr\.?|#)\s*#?(?<issue>[A-Za-z0-9]+(?:\.[A-Za-z0-9]+)?)(?:\s*[-:,–—]\s*(?<date>(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\s+\d{4}))?$/i
  );

  if (explicitIssue?.groups?.base && explicitIssue?.groups?.issue) {
    const baseTitle = explicitIssue.groups.base
      .replace(/[\s\-:,–—]+$/g, '')
      .trim();
    const iss = explicitIssue.groups.issue.trim();
    const date = explicitIssue.groups.date?.trim();
    const label = date ? `Issue ${iss} (${date})` : `Issue ${iss}`;
    return { baseTitle, versionLabel: withDisc(label) };
  }

  const discOrVol = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?:Cover\s*Dis[ck]|Companion\s*Dis[ck]|Sampler\s*Dis[ck]|Demo\s*Dis[ck]|Demo|Vol(?:ume)?\.?|v(?=\d))\s*#?(?<issue>\d+(?:\.\d+)?)(?:\s*[-:,–—]\s*(?<extra>.+))?$|^(?<base2>.+?)\s+D(?<issue2>\d{1,3})$/i
  );

  if (discOrVol?.groups) {
    const rawBase = discOrVol.groups.base || discOrVol.groups.base2;
    const rawIssue = discOrVol.groups.issue || discOrVol.groups.issue2;
    const extra = discOrVol.groups.extra?.trim();
    if (rawBase && rawIssue) {
      const label = extra
        ? `Issue ${rawIssue.trim()} (${extra})`
        : `Issue ${rawIssue.trim()}`;
      return {
        baseTitle: rawBase.replace(/[\s\-:,–—]+$/g, '').trim(),
        versionLabel: withDisc(label),
      };
    }
  }

  const dateIssue = cleaned.match(
    /^(?<base>.+?)(?:\s*[-:,–—]\s*|\s+)(?<date>(?:(?:Jampack|Vol(?:ume)?\.?)\s+)?(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:tember)?|Sept|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?|Spring|Summer|Fall|Autumn|Winter)(?:\s*[-/]?\s*(?:'?\d{2,4}))|\d{4}[-\s]?nen(?:\s*\d{1,2}[-\s]*gatsugou)?|\d{4}[-.\s]\d{1,2}(?:[-.]\d{1,2})?|\d{2}[-.]\d{4})$/i
  );

  if (dateIssue?.groups?.base && dateIssue?.groups?.date) {
    return {
      baseTitle: dateIssue.groups.base.replace(/[\s\-:,–—]+$/g, '').trim(),
      versionLabel: withDisc(`Issue ${dateIssue.groups.date.trim()}`),
    };
  }

  const existingIssue =
    item.finaleType && /^issue\b/i.test(item.finaleType.trim())
      ? item.finaleType.trim()
      : 'Issue';

  return {
    baseTitle: cleaned || rawTitle,
    versionLabel: withDisc(existingIssue),
  };
}

function parseBaseGameAndVersion(item: Game) {
  let rawTitle = item.title ?? '';
  const extractedDisc = extractDiscTag(rawTitle);

  if (extractedDisc) {
    rawTitle = rawTitle
      .replace(
        /\s*\((?:Disc\s*\d+(?:\s*of\s*\d+)?|Disk\s*[A-Z0-9]+(?:\s*of\s*\d+)?|Side\s*[A-Z0-9]+(?:\s*of\s*\d+)?)\)/gi,
        ''
      )
      .trim();
  }

  const normalizedFinale = item.finaleType
    ? normalizeBaseVersionLabel(item.finaleType)
    : '';

  if (
    normalizedFinale &&
    normalizedFinale !== 'Retail (v1.0)' &&
    rawTitle.endsWith(`(${item.finaleType})`)
  ) {
    const versionLabel =
      extractedDisc && !hasDiscTag(normalizedFinale)
        ? `${extractedDisc} • ${normalizedFinale}`
        : normalizedFinale;

    return {
      baseTitle: rawTitle
        .slice(0, rawTitle.length - item.finaleType!.length - 2)
        .trim(),
      versionLabel,
    };
  }

  const trailingTagPattern =
    /^(.*?)\s*[([](Rev\.?\s*[A-Za-z0-9.]+|v\d+[.\dA-Za-z]*|Version\s*[\d.]+|Alt\s*\d*|PRG\d+|Encrypted[^)\]]*|Beta[^)\]]*|Proto[^)\]]*|Prototype[^)\]]*|Demo[^)\]]*|Sample[^)\]]*|Virtual Console[^)\]]*|Re-Release|Unlicensed|Unl|Pirate|Homebrew|Aftermarket|ROM Hack|\d{4}-\d{2}-\d{2}|\d{4}-\d{2}|(?:(?:Title\s+Update|Update|Patch|DLC(?:\s+(?:Pack|Content))?|Add-?on|Unlock\s+Key|Additional\s+Content|Downloadable\s+Content|Season\s+Pass)(?:\s*#?\s*v?[\d.]+)?|TU\s*#?\s*\d+(?:\.\d+)*|v?[\d.]+\s*(?:Title\s+Update|Update|Patch)|UPD))[)\]]$/i;

  const strippedTags: string[] = [];
  let workingTitle = rawTitle.trim();
  let match = workingTitle.match(trailingTagPattern);

  while (match && match[1].trim()) {
    strippedTags.unshift(match[2].trim());
    workingTitle = match[1].trim();
    match = workingTitle.match(trailingTagPattern);
  }

  if (strippedTags.length > 0) {
    const combinedRawVer =
      normalizedFinale ||
      strippedTags.map((tag) => normalizeBaseVersionLabel(tag)).join(' • ');
    const versionLabel =
      extractedDisc && !hasDiscTag(combinedRawVer)
        ? `${extractedDisc} • ${combinedRawVer}`
        : combinedRawVer;

    return {
      baseTitle: workingTitle,
      versionLabel,
    };
  }

  const fallbackVer = normalizedFinale || 'Retail (v1.0)';
  let versionLabel = fallbackVer;

  if (extractedDisc && !hasDiscTag(fallbackVer)) {
    versionLabel =
      fallbackVer === 'Retail (v1.0)'
        ? extractedDisc
        : `${extractedDisc} • ${fallbackVer}`;
  }

  return {
    baseTitle: rawTitle.trim(),
    versionLabel,
  };
}

function getSeasonStatistics(games: Game[]) {
  let gameCount = 0;
  let romFileCount = 0;
  let totalGameCount = 0;
  let monitoredGameCount = 0;
  let hasMonitoredGames = false;
  const sizeOnDisk = 0;

  games.forEach((game) => {
    if (game.romFileId) {
      gameCount++;
      romFileCount++;
    } else if (game.monitored) {
      gameCount++;
    }

    if (game.monitored) {
      monitoredGameCount++;
      hasMonitoredGames = true;
    }

    totalGameCount++;
  });

  return {
    gameCount,
    romFileCount,
    totalGameCount,
    monitoredGameCount,
    hasMonitoredGames,
    sizeOnDisk,
  };
}

function useIsSearching(seriesId: number, seasonNumber: number) {
  const { data: commands } = useCommands();
  return isCommandExecuting(
    findCommand(commands, {
      name: CommandNames.RegionSearch,
      seriesId,
      seasonNumber,
    })
  );
}

interface PlatformDetailsSeasonProps {
  seriesId: number;
  monitored: boolean;
  seasonNumber: number;
  statistics?: Statistics;
  title?: string;
  isExpanded?: boolean;
  onExpandPress: (seasonNumber: number, isExpanded: boolean) => void;
}

function PlatformDetailsRegion({
  seriesId,
  monitored,
  seasonNumber,
  statistics = {} as Statistics,
  title,
  isExpanded,
  onExpandPress,
}: PlatformDetailsSeasonProps) {
  const executeCommand = useExecuteCommand();
  const series = useSingleSeries(seriesId)!;
  const {
    monitored: seriesMonitored,
    path,
    titleSlug,
    collectionStrategy = 0,
    revisionPreference = 0,
  } = series;
  const platformTitle = series?.title;
  const { data: items } = useRegionGames(seriesId, seasonNumber);

  const { columns, sortKey, sortDirection } = useGameOptions();

  const isRaSupported = isPlatformRetroAchievementsSupported(
    titleSlug || platformTitle
  );

  const effectiveColumns = useMemo(() => {
    if (!isRaSupported) {
      return columns.filter((col) => col.name !== 'achievements');
    }

    return columns;
  }, [columns, isRaSupported]);

  const isSmallScreen = useAppDimension('isSmallScreen');
  const isSearching = useIsSearching(seriesId, seasonNumber);

  const { isTogglingSeasonMonitored, toggleSeasonMonitored } =
    useToggleSeasonMonitored(seriesId);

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
    formatSeason(seasonNumber, false, titleSlug) ??
    translate('RegionNumberToken', { regionNumber: seasonNumber });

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
    const groupsMap = new Map<
      string,
      { item: Game; versionLabel: string; baseTitle: string }[]
    >();

    items.forEach((item) => {
      const { baseTitle, versionLabel } =
        seasonNumber === 8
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

      // Sort unencrypted retail base releases first, then encrypted retail, then updates/DLC, then pre-releases (Demo/Beta/Proto/Sample)
      const getEntryBucket = (entry: (typeof uniqueEntries)[number]) => {
        if (
          seasonNumber !== 8 &&
          isPreReleaseLabel(
            entry.versionLabel,
            entry.item.title,
            entry.item.overview
          )
        ) {
          return 3;
        }

        if (isUpdateLabel(entry.versionLabel, entry.item.title)) {
          return 2;
        }

        if (isEncryptedLabel(entry.versionLabel)) {
          return 1;
        }

        return 0;
      };

      const sortAscending =
        seasonNumber === 8 || (!isCompletionist && preferOriginalRelease);

      const entries = [...uniqueEntries].sort((a, b) => {
        const aBucket = getEntryBucket(a);
        const bBucket = getEntryBucket(b);

        if (aBucket !== bBucket) {
          return aBucket - bBucket;
        }

        const aVer = parseCleanVersion(a.versionLabel);
        const bVer = parseCleanVersion(b.versionLabel);

        if (aVer !== bVer) {
          return sortAscending
            ? compareVersions(aVer, bVer)
            : compareVersions(bVer, aVer);
        }

        const aDisc = parseDiscNumber(a.versionLabel, a.item.title);
        const bDisc = parseDiscNumber(b.versionLabel, b.item.title);
        return aDisc - bDisc;
      });

      const retailEntries =
        seasonNumber === 8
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
      if (!isCompletionist && seasonNumber !== 8 && retailEntries.length === 0) {
        return;
      }

      let effectiveEntries = entries;

      if (!isCompletionist && seasonNumber !== 8) {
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
  }, [items, isCompletionist, preferOriginalRelease, expandedGameGroups]);

  const handleMonitorSeasonPress = useCallback(
    (value: boolean) => {
      toggleSeasonMonitored({
        seasonNumber,
        monitored: value,
      });
    },
    [seasonNumber, toggleSeasonMonitored]
  );

  const handleExpandPress = useCallback(() => {
    onExpandPress(seasonNumber, !isExpanded);
  }, [seasonNumber, isExpanded, onExpandPress]);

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
      seriesId,
      seasonNumber,
    });
  }, [seriesId, seasonNumber, executeCommand]);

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

    onExpandPress(seasonNumber, false);
  }, [items, seriesId, seasonNumber, onExpandPress]);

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

  if (
    (items && items.length === 0) ||
    (statistics?.totalGameCount === 0 && (!items || items.length === 0))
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
                  seriesId={seriesId}
                  seasonNumber={seasonNumber}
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
        seriesId={seriesId}
        seasonNumber={seasonNumber}
        onModalClose={handleOrganizeModalClose}
      />

      <InteractiveImportModal
        isOpen={isManageGamesOpen}
        seriesId={seriesId}
        seasonNumber={seasonNumber}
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
        seriesId={seriesId}
        seasonNumber={seasonNumber}
        onModalClose={handleHistoryModalClose}
      />

      <RegionInteractiveSearchModal
        isOpen={isInteractiveSearchModalOpen}
        gameCount={totalGameCount}
        seriesId={seriesId}
        seasonNumber={seasonNumber}
        onModalClose={handleInteractiveSearchModalClose}
      />
    </div>
  );
}

export default PlatformDetailsRegion;
