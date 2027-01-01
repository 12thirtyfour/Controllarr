import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useLocation } from 'react-router-dom';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import SelectInputStyle from 'Components/Form/SelectInput.module.css';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { icons, inputTypes, kinds, sizes } from 'Helpers/Props';
import Platform from 'Platform/Platform';
import usePlatform from 'Platform/usePlatform';
import settingsStyles from 'Settings/Settings.module.css';
import { CheckInputChanged, InputChanged } from 'typings/inputs';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';

interface LibraryPlatformItem {
  id: number;
  title: string;
  titleSlug: string;
  fileCount: number;
}

interface LibraryProfileItem {
  profile: string | number;
  name: string;
  category: string;
  supportsZipPerRom: boolean;
  supportsChdForOpticalDiscs: boolean;
  supportsRvzForGameCubeWii: boolean;
  platforms: LibraryPlatformItem[];
}

type ExportFilterMode = 'all' | 'verifiedRetail' | 'monitored';
type ExportDeduplicationMode = 'completionist' | '1g1rPerRegion' | '1g1r';

interface DiskSpaceItem {
  path: string;
  label: string;
  freeSpace: number;
  totalSpace: number;
}

interface RootFolderItem {
  id: number;
  path: string;
  freeSpace?: number;
  totalSpace?: number;
}

const NON_RETAIL_REGIONS = new Set([0, 5, 6, 7, 8, 9]);

const EXPORT_FILTER_LABELS: Record<ExportFilterMode, string> = {
  all: 'All Owned ROMs',
  verifiedRetail: 'Verified Retail Only',
  monitored: 'Monitored Games Only',
};

const EXPORT_DEDUPLICATION_LABELS: Record<ExportDeduplicationMode, string> = {
  completionist: 'Completionist',
  '1g1rPerRegion': '1G1R per Region',
  '1g1r': '1G1R',
};

const ONION_SYSTEM_MAP: Record<string, string> = {
  snes: 'SFC',
  'super-nintendo-entertainment-system': 'SFC',
  nes: 'FC',
  'nintendo-entertainment-system': 'FC',
  'game-boy': 'GB',
  gb: 'GB',
  'game-boy-color': 'GBC',
  gbc: 'GBC',
  'game-boy-advance': 'GBA',
  gba: 'GBA',
  'nintendo-ds': 'NDS',
  nds: 'NDS',
  genesis: 'MD',
  'sega-genesis': 'MD',
  'mega-drive': 'MD',
  'sega-cd': 'SEGACD',
  'master-system': 'MS',
  'game-gear': 'GG',
  playstation: 'PS',
  'sony-playstation': 'PS',
  ps1: 'PS',
  psx: 'PS',
};

const POCKET_CORE_MAP: Record<string, string> = {
  snes: 'snes',
  'super-nintendo-entertainment-system': 'snes',
  nes: 'nes',
  'nintendo-entertainment-system': 'nes',
  'game-boy': 'gb',
  gb: 'gb',
  'game-boy-color': 'gbc',
  gbc: 'gbc',
  'game-boy-advance': 'gba',
  gba: 'gba',
  genesis: 'genesis',
  'sega-genesis': 'genesis',
  'master-system': 'sms',
  'game-gear': 'gg',
};

const MISTER_CORE_MAP: Record<string, string> = {
  snes: 'SNES',
  'super-nintendo-entertainment-system': 'SNES',
  nes: 'NES',
  'nintendo-entertainment-system': 'NES',
  'game-boy': 'GAMEBOY',
  gb: 'GAMEBOY',
  'game-boy-color': 'GBC',
  gbc: 'GBC',
  'game-boy-advance': 'GBA',
  gba: 'GBA',
  'nintendo-64': 'N64',
  n64: 'N64',
  genesis: 'Genesis',
  'sega-genesis': 'Genesis',
  'mega-drive': 'Genesis',
  'sega-cd': 'MegaCD',
  'master-system': 'SMS',
  'game-gear': 'GameGear',
  playstation: 'PSX',
  'sony-playstation': 'PSX',
  ps1: 'PSX',
  psx: 'PSX',
  'sega-saturn': 'Saturn',
  saturn: 'Saturn',
  'turbografx-16': 'TGFX16',
  'pc-engine': 'TGFX16',
};

const ES_SLUG_MAP: Record<string, string> = {
  snes: 'snes',
  'super-nintendo-entertainment-system': 'snes',
  nes: 'nes',
  'nintendo-entertainment-system': 'nes',
  'game-boy': 'gb',
  gb: 'gb',
  'game-boy-color': 'gbc',
  gbc: 'gbc',
  'game-boy-advance': 'gba',
  gba: 'gba',
  'nintendo-64': 'n64',
  n64: 'n64',
  'nintendo-ds': 'nds',
  nds: 'nds',
  gamecube: 'gc',
  'nintendo-gamecube': 'gc',
  genesis: 'megadrive',
  'sega-genesis': 'megadrive',
  'mega-drive': 'megadrive',
  'sega-cd': 'segacd',
  'master-system': 'mastersystem',
  'game-gear': 'gamegear',
  'sega-saturn': 'saturn',
  dreamcast: 'dreamcast',
  'sega-dreamcast': 'dreamcast',
  playstation: 'psx',
  'sony-playstation': 'psx',
  ps1: 'psx',
  psx: 'psx',
  'playstation-2': 'ps2',
  ps2: 'ps2',
};

function normalizeMountPath(raw: string): string {
  return raw.trim().replace(/\\/g, '/').replace(/\/+$/, '').toLowerCase();
}

function estimatePlatformExport(
  libraryPlatform: LibraryPlatformItem,
  fullPlatform: Platform | undefined,
  filter: ExportFilterMode
): { fileCount: number; sizeBytes: number } {
  const baseCount = libraryPlatform.fileCount;
  const totalSize = fullPlatform?.statistics?.sizeOnDisk ?? 0;

  if (!fullPlatform || filter === 'all') {
    return { fileCount: baseCount, sizeBytes: totalSize };
  }

  const seasons = fullPlatform.seasons ?? [];

  if (filter === 'verifiedRetail') {
    if (seasons.length > 0) {
      const retailSeasons = seasons.filter(
        (s) => !NON_RETAIL_REGIONS.has(s.regionNumber)
      );
      const retailCount = retailSeasons.reduce(
        (sum, s) => sum + (s.statistics?.romFileCount ?? 0),
        0
      );
      const retailSize = retailSeasons.reduce(
        (sum, s) => sum + (s.statistics?.sizeOnDisk ?? 0),
        0
      );

      if (retailCount > 0 || retailSize > 0) {
        return {
          fileCount: Math.min(baseCount, retailCount),
          sizeBytes: retailSize,
        };
      }
    }

    return { fileCount: baseCount, sizeBytes: totalSize };
  }

  // filter === 'monitored'
  if (!fullPlatform.monitored) {
    return { fileCount: 0, sizeBytes: 0 };
  }

  if (seasons.length > 0) {
    const monitoredSeasons = seasons.filter((s) => s.monitored);
    const monitoredCount = monitoredSeasons.reduce(
      (sum, s) => sum + (s.statistics?.romFileCount ?? 0),
      0
    );
    const monitoredSize = monitoredSeasons.reduce(
      (sum, s) => sum + (s.statistics?.sizeOnDisk ?? 0),
      0
    );

    return {
      fileCount: Math.min(baseCount, monitoredCount),
      sizeBytes: monitoredSize,
    };
  }

  const totalGames = fullPlatform.statistics?.totalGameCount ?? 0;
  const monitoredGames = fullPlatform.statistics?.monitoredGameCount ?? 0;

  if (totalGames > 0 && monitoredGames < totalGames) {
    const ratio = monitoredGames / totalGames;
    return {
      fileCount: Math.round(baseCount * ratio),
      sizeBytes: Math.round(totalSize * ratio),
    };
  }

  return { fileCount: baseCount, sizeBytes: totalSize };
}

function buildDryRunFolders(
  profile: LibraryProfileItem,
  platforms: {
    platform: LibraryPlatformItem;
    fileCount: number;
    sizeBytes: number;
  }[],
  targetMountPath: string,
  includeBios: boolean,
  includeSaves: boolean
): string[] {
  const rawRoot = targetMountPath.trim();
  const isWindowsRoot = /^[a-zA-Z]:/.test(rawRoot) || rawRoot.includes('\\');
  const sep = isWindowsRoot ? '\\' : '/';
  const rootPrefix = rawRoot ? rawRoot.replace(/[\\/]+$/, '') : '<SD_ROOT>';

  const joinPath = (...parts: string[]) =>
    [rootPrefix, ...parts.filter(Boolean)].join(sep);

  const profileKey = String(profile.profile).toLowerCase();
  const lines: string[] = [];

  const resolveKey = (p: LibraryPlatformItem) =>
    (p.titleSlug || p.title || '').toLowerCase().trim();

  platforms.forEach(({ platform, fileCount, sizeBytes }) => {
    const slugKey = resolveKey(platform);
    const sizeNote = sizeBytes > 0 ? `, ~${formatBytes(sizeBytes)}` : '';
    const countNote = `(${fileCount} ${
      fileCount === 1 ? 'ROM' : 'ROMs'
    }${sizeNote})`;

    let romFolder = '';
    let saveFolder = '';

    switch (profileKey) {
      case '0':
      case 'onionos':
      case '10':

      // falls through
      case 'garlicos': {
        const sys =
          ONION_SYSTEM_MAP[slugKey] ?? platform.titleSlug.toUpperCase();
        romFolder = joinPath('Roms', sys);

        if (includeSaves) {
          saveFolder = joinPath('Saves', 'CurrentProfile', 'saves', sys);
        }

        break;
      }

      case '1':

      // falls through
      case 'analoguepocket': {
        const core =
          POCKET_CORE_MAP[slugKey] ?? platform.titleSlug.toLowerCase();
        romFolder = joinPath('Assets', core, 'common', '<A-F|G-M|N-S|T-Z>');

        if (includeSaves) {
          saveFolder = joinPath('Saves', core, 'common');
        }

        break;
      }

      case '2':
      case 'everdrive':
        romFolder = joinPath(platform.title, '<A-F|G-M|N-S|T-Z>');
        break;
      case '3':
      case 'fxpakpro':
        romFolder = joinPath('sd2snes', '<A-F|G-M|N-S|T-Z>');
        break;
      case '4':
      case 'ezflash':
        romFolder = joinPath('ROMS', '<A-F|G-M|N-S|T-Z>');
        break;
      case '5':
      case 'r4':
        romFolder = joinPath('Games', '<A-F|G-M|N-S|T-Z>');
        break;
      case '6':

      // falls through
      case 'mister': {
        const core = MISTER_CORE_MAP[slugKey] ?? platform.title;
        romFolder = joinPath('games', core, '<A-F|G-M|N-S|T-Z>');

        if (includeSaves) {
          saveFolder = joinPath('saves', core);
        }

        break;
      }

      case '7':
      case 'retroarch':
        romFolder = joinPath('downloads', platform.title);

        if (includeSaves) {
          saveFolder = joinPath('saves', platform.title);
        }

        break;
      case '8':
      case 'batocera':
      case '11':

      // falls through
      case 'arkos': {
        const esSlug = ES_SLUG_MAP[slugKey] ?? platform.titleSlug.toLowerCase();
        romFolder = joinPath('roms', esSlug);

        if (includeSaves) {
          saveFolder = joinPath('saves', esSlug);
        }

        break;
      }

      case '9':

      // falls through
      case 'emulationstation': {
        const esSlug = ES_SLUG_MAP[slugKey] ?? platform.titleSlug.toLowerCase();
        romFolder = joinPath('ROMs', esSlug);

        if (includeSaves) {
          saveFolder = joinPath('saves', esSlug);
        }

        break;
      }

      case '12':
      case 'twilightmenu':
        romFolder = joinPath('roms', 'nds', '<A-F|G-M|N-S|T-Z>');
        break;
      case '13':
      case 'swissgamecube':
        romFolder = joinPath('games', '<A-F|G-M|N-S|T-Z>');
        break;
      case '14':
      case 'xstation':
        romFolder = joinPath('00xstation', '<A-F|G-M|N-S|T-Z>');
        break;
      case '15':
      case 'fenrir':
        romFolder = joinPath('saturn', '<A-F|G-M|N-S|T-Z>');
        break;
      case '16':
      case 'gdemu':
        romFolder = joinPath('GDEMU', '<A-F|G-M|N-S|T-Z>');
        break;
      default:
        romFolder = joinPath(platform.titleSlug || platform.title);
        break;
    }

    lines.push(`${romFolder}${sep}  ${countNote}`);

    if (saveFolder) {
      lines.push(`  └─ ${saveFolder}${sep}  (Converted Saves)`);
    }
  });

  if (includeBios && platforms.length > 0) {
    if (profileKey === '6' || profileKey === 'mister') {
      lines.push(`${joinPath('games', '<Core>', 'boot.rom')}  (Verified BIOS)`);
    } else if (profileKey === '7' || profileKey === 'retroarch') {
      lines.push(`${joinPath('system')}${sep}  (Verified BIOS)`);
    } else if (
      profileKey === '8' ||
      profileKey === 'batocera' ||
      profileKey === '11' ||
      profileKey === 'arkos'
    ) {
      lines.push(`${joinPath('bios')}${sep}  (Verified BIOS)`);
    } else {
      lines.push(`${joinPath('BIOS')}${sep}  (Verified BIOS)`);
    }
  }

  return lines;
}

interface LibraryExportRequest {
  profile: string | number;
  platformIds: number[];
  targetMountPath: string;
  overwrite: boolean;
  useCartridgeCompression: boolean;
  useDiscCompression: boolean;
  includeBios: boolean;
  includeSaves: boolean;
  savesSourcePath?: string;
  exportFilter?: ExportFilterMode;
  deduplicationMode?: ExportDeduplicationMode;
}

interface LibraryExportResult {
  exportedCount: number;
  exportedSaveCount?: number;
  convertedSaveCount?: number;
  destinationPaths: string[];
  targetMountPath: string;
}

interface SaveSyncPresetInfo {
  key: string;
  name: string;
  description: string;
  relativeSavesRoot: string;
}

interface SaveSyncScanResult {
  sourceRoot: string;
  backupRoot: string;
  totalCount: number;
  newCount: number;
  updatedCount: number;
  inSyncCount: number;
  totalBytes: number;
}

interface SaveSyncRequest {
  sourceMountPath: string;
  backupPath: string;
  preset: string;
  direction: number;
  keepPreviousBackup: boolean;
}

interface SaveSyncResult {
  copiedToBackupCount: number;
  restoredToDeviceCount: number;
  skippedCount: number;
  backedUpPreviousCount: number;
  bytesTransferred: number;
  errors: string[];
}

function ExportToSdPage() {
  const location = useLocation();
  const initialTab = useMemo<'export' | 'savesync'>(() => {
    const params = new URLSearchParams(location.search);
    return params.get('tab') === 'savesync' ? 'savesync' : 'export';
  }, [location.search]);

  const { seriesMap } = usePlatform();

  const { data: diskSpaces = [] } = useApiQuery<DiskSpaceItem[]>({
    path: '/diskspace',
  });

  const { data: rootFolders = [] } = useApiQuery<RootFolderItem[]>({
    path: '/rootfolder',
  });

  const {
    data: libraryProfiles,
    isFetching: isProfilesFetching,
    error: profilesError,
  } = useApiQuery<LibraryProfileItem[]>({
    path: '/sdcardexport/library-profiles',
  });

  const {
    mutate: runExport,
    isPending: isExporting,
    error: exportError,
    isSuccess: isExportSuccess,
    data: exportResult,
  } = useApiMutation<LibraryExportResult, LibraryExportRequest>({
    path: '/sdcardexport/library',
    method: 'POST',
  });

  const [selectedProfileKey, setSelectedProfileKey] = useState<string>('');
  const [selectedPlatformIds, setSelectedPlatformIds] = useState<number[]>([]);
  const [exportFilter, setExportFilter] = useState<ExportFilterMode>('all');
  const [deduplicationMode, setDeduplicationMode] =
    useState<ExportDeduplicationMode>('completionist');
  const [showDryRunPreview, setShowDryRunPreview] = useState(false);
  const [activeTab, setActiveTab] = useState<'export' | 'savesync'>(initialTab);

  useEffect(() => {
    setActiveTab(initialTab);
  }, [initialTab]);
  const [useCartridgeCompression, setUseCartridgeCompression] = useState(false);
  const [useDiscCompression, setUseDiscCompression] = useState(false);
  const [includeBios, setIncludeBios] = useState(false);
  const [includeSaves, setIncludeSaves] = useState(false);
  const [savesSourcePath, setSavesSourcePath] = useState('');
  const [targetMountPath, setTargetMountPath] = useState('');
  const [overwrite, setOverwrite] = useState(false);

  const [savePreset, setSavePreset] = useState('mister');
  const [saveSourcePath, setSaveSourcePath] = useState('');
  const [saveBackupPath, setSaveBackupPath] = useState('');
  const [saveDirection, setSaveDirection] = useState('0');
  const [keepPreviousBackup, setKeepPreviousBackup] = useState(true);

  const { data: savePresets = [] } = useApiQuery<SaveSyncPresetInfo[]>({
    path: '/savesync/presets',
  });

  const {
    mutate: scanSaves,
    isPending: isScanningSaves,
    data: saveScanResult,
    error: saveScanError,
  } = useApiMutation<
    SaveSyncScanResult,
    { sourceMountPath: string; backupPath: string; preset: string }
  >({
    path: '/savesync/scan',
    method: 'POST',
  });

  const {
    mutate: syncSaves,
    isPending: isSyncingSaves,
    data: saveSyncResult,
    error: saveSyncError,
  } = useApiMutation<SaveSyncResult, SaveSyncRequest>({
    path: '/savesync/sync',
    method: 'POST',
  });

  useEffect(() => {
    if (libraryProfiles && libraryProfiles.length > 0 && !selectedProfileKey) {
      const first = libraryProfiles[0];
      setSelectedProfileKey(String(first.profile));
      setSelectedPlatformIds(first.platforms.map((p) => p.id));
    }
  }, [libraryProfiles, selectedProfileKey]);

  const activeProfile = useMemo(() => {
    if (!libraryProfiles || libraryProfiles.length === 0) {
      return null;
    }

    return (
      libraryProfiles.find((p) => String(p.profile) === selectedProfileKey) ??
      libraryProfiles[0]
    );
  }, [libraryProfiles, selectedProfileKey]);

  const groupedProfiles = useMemo(() => {
    if (!libraryProfiles) {
      return [];
    }

    const groups: { category: string; items: LibraryProfileItem[] }[] = [];
    libraryProfiles.forEach((p) => {
      let group = groups.find((g) => g.category === p.category);

      if (!group) {
        group = { category: p.category, items: [] };
        groups.push(group);
      }

      group.items.push(p);
    });
    return groups;
  }, [libraryProfiles]);

  const handleProfileChange = useCallback(
    (event: React.ChangeEvent<HTMLSelectElement>) => {
      const nextKey = event.target.value;
      setSelectedProfileKey(nextKey);
      const nextProfile = libraryProfiles?.find(
        (p) => String(p.profile) === nextKey
      );
      setSelectedPlatformIds(
        nextProfile ? nextProfile.platforms.map((p) => p.id) : []
      );

      if (nextProfile && !nextProfile.supportsZipPerRom) {
        setUseCartridgeCompression(false);
      }

      if (
        nextProfile &&
        !nextProfile.supportsChdForOpticalDiscs &&
        !nextProfile.supportsRvzForGameCubeWii
      ) {
        setUseDiscCompression(false);
      }
    },
    [libraryProfiles]
  );

  const handlePlatformCheckboxChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      const platformId = Number(event.currentTarget.dataset.platformId);
      const { checked } = event.currentTarget;

      if (Number.isNaN(platformId)) {
        return;
      }

      setSelectedPlatformIds((prev) => {
        if (checked) {
          return prev.includes(platformId) ? prev : [...prev, platformId];
        }

        return prev.filter((id) => id !== platformId);
      });
    },
    []
  );

  const handleSelectAllPlatforms = useCallback(() => {
    if (!activeProfile) {
      return;
    }

    setSelectedPlatformIds(activeProfile.platforms.map((p) => p.id));
  }, [activeProfile]);

  const handleClearAllPlatforms = useCallback(() => {
    setSelectedPlatformIds([]);
  }, []);

  const handleCartridgeCompressionChange = useCallback(
    ({ value }: CheckInputChanged) => {
      setUseCartridgeCompression(value);
    },
    []
  );

  const handleDiscCompressionChange = useCallback(
    ({ value }: CheckInputChanged) => {
      setUseDiscCompression(value);
    },
    []
  );

  const handleIncludeBiosChange = useCallback(
    ({ value }: CheckInputChanged) => {
      setIncludeBios(value);
    },
    []
  );

  const handleTargetMountPathChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setTargetMountPath(value);
    },
    []
  );

  const handleOverwriteChange = useCallback(({ value }: CheckInputChanged) => {
    setOverwrite(value);
  }, []);

  const handleExportPress = useCallback(() => {
    if (!activeProfile || !targetMountPath.trim()) {
      return;
    }

    runExport({
      profile: activeProfile.profile,
      platformIds: selectedPlatformIds,
      targetMountPath: targetMountPath.trim(),
      overwrite,
      useCartridgeCompression,
      useDiscCompression,
      includeBios,
      includeSaves,
      savesSourcePath:
        includeSaves && savesSourcePath.trim()
          ? savesSourcePath.trim()
          : undefined,
      exportFilter,
      deduplicationMode,
    });
  }, [
    activeProfile,
    targetMountPath,
    selectedPlatformIds,
    overwrite,
    useCartridgeCompression,
    useDiscCompression,
    includeBios,
    includeSaves,
    savesSourcePath,
    exportFilter,
    deduplicationMode,
    runExport,
  ]);

  const selectedPlatformEstimates = useMemo(() => {
    if (!activeProfile) {
      return [];
    }

    return activeProfile.platforms
      .filter((p) => selectedPlatformIds.includes(p.id))
      .map((platform) => {
        const estimate = estimatePlatformExport(
          platform,
          seriesMap.get(platform.id),
          exportFilter
        );
        return {
          platform,
          ...estimate,
        };
      });
  }, [activeProfile, exportFilter, selectedPlatformIds, seriesMap]);

  const estimatedTotals = useMemo(() => {
    return selectedPlatformEstimates.reduce(
      (acc, item) => ({
        fileCount: acc.fileCount + item.fileCount,
        sizeBytes: acc.sizeBytes + item.sizeBytes,
      }),
      { fileCount: 0, sizeBytes: 0 }
    );
  }, [selectedPlatformEstimates]);

  const matchedTargetSpace = useMemo(() => {
    const normalizedTarget = normalizeMountPath(targetMountPath);

    if (!normalizedTarget) {
      return null;
    }

    interface MountSpaceCandidate {
      path: string;
      label?: string;
      freeSpace: number;
      totalSpace?: number;
    }

    const candidates: MountSpaceCandidate[] = [];

    diskSpaces.forEach((d) => {
      if (d.path && typeof d.freeSpace === 'number') {
        candidates.push({
          path: d.path,
          label: d.label,
          freeSpace: d.freeSpace,
          totalSpace: d.totalSpace,
        });
      }
    });

    rootFolders.forEach((rf) => {
      if (rf.path && typeof rf.freeSpace === 'number') {
        candidates.push({
          path: rf.path,
          freeSpace: rf.freeSpace,
          totalSpace: rf.totalSpace,
        });
      }
    });

    let bestMatch: MountSpaceCandidate | null = null;
    let bestLength = -1;

    for (const candidate of candidates) {
      const normCandidate = normalizeMountPath(candidate.path);

      if (normCandidate) {
        const isMatch =
          normalizedTarget === normCandidate ||
          normalizedTarget.startsWith(`${normCandidate}/`) ||
          (normCandidate.endsWith(':') &&
            normalizedTarget.startsWith(`${normCandidate}/`));

        if (isMatch && normCandidate.length > bestLength) {
          bestMatch = candidate;
          bestLength = normCandidate.length;
        }
      }
    }

    return bestMatch;
  }, [diskSpaces, rootFolders, targetMountPath]);

  const exceedsFreeSpace = Boolean(
    matchedTargetSpace &&
      estimatedTotals.sizeBytes > 0 &&
      estimatedTotals.sizeBytes > matchedTargetSpace.freeSpace
  );

  const dryRunLines = useMemo(() => {
    if (!activeProfile || selectedPlatformEstimates.length === 0) {
      return [];
    }

    return buildDryRunFolders(
      activeProfile,
      selectedPlatformEstimates,
      targetMountPath,
      includeBios,
      includeSaves
    );
  }, [
    activeProfile,
    includeBios,
    includeSaves,
    selectedPlatformEstimates,
    targetMountPath,
  ]);

  const canExport =
    Boolean(activeProfile) &&
    selectedPlatformIds.length > 0 &&
    Boolean(targetMountPath.trim()) &&
    !isExporting;

  const handleSelectExportTab = useCallback(() => {
    setActiveTab('export');
  }, []);

  const handleSelectSaveSyncTab = useCallback(() => {
    setActiveTab('savesync');
  }, []);

  const handleExportFilterChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      setExportFilter(e.target.value as ExportFilterMode);
    },
    []
  );

  const handleDeduplicationModeChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      setDeduplicationMode(e.target.value as ExportDeduplicationMode);
    },
    []
  );

  const handleIncludeSavesChange = useCallback(
    ({ value }: CheckInputChanged) => {
      setIncludeSaves(Boolean(value));
    },
    []
  );

  const handleSavesSourcePathChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setSavesSourcePath(value);
    },
    []
  );

  const handleToggleDryRunPreview = useCallback(() => {
    setShowDryRunPreview((prev) => !prev);
  }, []);

  const handleSavePresetChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      setSavePreset(e.target.value);
    },
    []
  );

  const handleSaveSourcePathChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setSaveSourcePath(value);
    },
    []
  );

  const handleSaveBackupPathChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setSaveBackupPath(value);
    },
    []
  );

  const handleSaveDirectionChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      setSaveDirection(e.target.value);
    },
    []
  );

  const handleKeepPreviousBackupChange = useCallback(
    ({ value }: CheckInputChanged) => {
      setKeepPreviousBackup(Boolean(value));
    },
    []
  );

  const handleScanSavesPress = useCallback(() => {
    scanSaves({
      sourceMountPath: saveSourcePath.trim(),
      backupPath: saveBackupPath.trim(),
      preset: savePreset,
    });
  }, [saveBackupPath, savePreset, saveSourcePath, scanSaves]);

  const handleSyncSavesPress = useCallback(() => {
    syncSaves({
      sourceMountPath: saveSourcePath.trim(),
      backupPath: saveBackupPath.trim(),
      preset: savePreset,
      direction: Number(saveDirection),
      keepPreviousBackup,
    });
  }, [
    keepPreviousBackup,
    saveBackupPath,
    saveDirection,
    savePreset,
    saveSourcePath,
    syncSaves,
  ]);

  return (
    <PageContent title="Export to SD Card">
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Utilities')}
            title="Export to SD Card"
          />

          <div
            role="tablist"
            aria-label="Export to SD Card sections"
            style={{
              display: 'flex',
              gap: '8px',
              marginBottom: '16px',
              borderBottom: '1px solid var(--borderColor)',
              paddingBottom: '8px',
            }}
          >
            <Button
              kind={activeTab === 'export' ? kinds.PRIMARY : kinds.DEFAULT}
              size={sizes.SMALL}
              onPress={handleSelectExportTab}
            >
              SD Card Export
            </Button>
            <Button
              kind={activeTab === 'savesync' ? kinds.PRIMARY : kinds.DEFAULT}
              size={sizes.SMALL}
              onPress={handleSelectSaveSyncTab}
            >
              Save-File Backup Sync
            </Button>
          </div>

          {activeTab === 'export' ? (
            <>
              {isProfilesFetching ? <LoadingIndicator /> : null}

              {profilesError ? (
                <Alert kind={kinds.DANGER}>
                  Unable to load library hardware export profiles.
                </Alert>
              ) : null}

              {!isProfilesFetching &&
              !profilesError &&
              (!libraryProfiles || libraryProfiles.length === 0) ? (
                <Alert kind={kinds.INFO}>
                  No populated platforms were found in your active library.
                  Import or download ROMs for at least one platform before
                  exporting to an SD card.
                </Alert>
              ) : null}

              {activeProfile ? (
                <Form>
                  <FieldSet
                    legend="1. Target Hardware Profile"
                    caption="Filtered to hardware profiles compatible with platforms currently populated in your library."
                  >
                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Hardware Profile</FormLabel>
                      <FormInputHelpText text="Select the flash-cart, ODE, handheld OS, or emulation frontend for your SD card" />
                      <select
                        className={SelectInputStyle.select}
                        value={String(activeProfile.profile)}
                        onChange={handleProfileChange}
                      >
                        {groupedProfiles.map((group) => (
                          <optgroup key={group.category} label={group.category}>
                            {group.items.map((item) => (
                              <option
                                key={String(item.profile)}
                                value={String(item.profile)}
                              >
                                {item.name} ({item.platforms.length} populated{' '}
                                {item.platforms.length === 1
                                  ? 'platform'
                                  : 'platforms'}
                                )
                              </option>
                            ))}
                          </optgroup>
                        ))}
                      </select>
                    </FormRow>
                  </FieldSet>

                  <FieldSet
                    legend="2. Select Platforms to Export"
                    caption="Choose which populated platforms from your library should be copied to the target SD card."
                  >
                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Export Filter</FormLabel>
                      <FormInputHelpText text="Filter which ROMs from the selected platforms are included in the export estimate and target layout" />
                      <select
                        className={SelectInputStyle.select}
                        aria-label="Export Filter"
                        value={exportFilter}
                        onChange={handleExportFilterChange}
                      >
                        <option value="all">All Owned ROMs</option>
                        <option value="verifiedRetail">
                          Verified Retail Only
                        </option>
                        <option value="monitored">Monitored Games Only</option>
                      </select>
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>ROM Selection Mode</FormLabel>
                      <FormInputHelpText text="Choose whether to export every matching revision and variant (Completionist), 1 best ROM per game in each region (1G1R per Region), or 1 best ROM per game across all regions (1G1R)" />
                      <select
                        className={SelectInputStyle.select}
                        aria-label="ROM Selection Mode"
                        value={deduplicationMode}
                        onChange={handleDeduplicationModeChange}
                      >
                        <option value="completionist">
                          Completionist (All Revisions &amp; Variants)
                        </option>
                        <option value="1g1rPerRegion">
                          1G1R per Region (Best Revision per Region)
                        </option>
                        <option value="1g1r">
                          1G1R (1 Game, 1 ROM — Preferred Region)
                        </option>
                      </select>
                    </FormRow>

                    <div
                      style={{
                        marginBottom: '12px',
                        display: 'flex',
                        gap: '8px',
                      }}
                    >
                      <Button
                        size={sizes.SMALL}
                        onPress={handleSelectAllPlatforms}
                      >
                        Select All
                      </Button>
                      <Button
                        size={sizes.SMALL}
                        onPress={handleClearAllPlatforms}
                      >
                        Clear All
                      </Button>
                    </div>

                    <div
                      style={{
                        display: 'grid',
                        gridTemplateColumns:
                          'repeat(auto-fill, minmax(260px, 1fr))',
                        gap: '10px',
                      }}
                    >
                      {activeProfile.platforms.map((platform) => {
                        const checked = selectedPlatformIds.includes(
                          platform.id
                        );
                        const estimate = estimatePlatformExport(
                          platform,
                          seriesMap.get(platform.id),
                          exportFilter
                        );
                        return (
                          <label
                            key={platform.id}
                            style={{
                              display: 'flex',
                              alignItems: 'center',
                              gap: '8px',
                              padding: '8px 12px',
                              border: '1px solid var(--borderColor)',
                              borderRadius: '6px',
                              cursor: 'pointer',
                            }}
                          >
                            <input
                              type="checkbox"
                              data-platform-id={platform.id}
                              checked={checked}
                              onChange={handlePlatformCheckboxChange}
                            />
                            <span>
                              <strong>{platform.title}</strong> (
                              {estimate.fileCount}{' '}
                              {estimate.fileCount === 1 ? 'file' : 'files'}
                              {estimate.sizeBytes > 0
                                ? ` · ${formatBytes(estimate.sizeBytes)}`
                                : ''}
                              )
                            </span>
                          </label>
                        );
                      })}
                    </div>
                  </FieldSet>

                  <FieldSet
                    legend="3. Compression & Format Compatibility"
                    caption="Configure cartridge and optical disc compression for the selected target hardware."
                  >
                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Use Cartridge Compression</FormLabel>
                      <FormInputHelpText
                        text={
                          activeProfile.supportsZipPerRom
                            ? `${activeProfile.name} supports per-ROM .zip archives for cartridge ROMs.`
                            : `Warning: ${activeProfile.name} requires uncompressed raw cartridge ROMs — zipped ROMs will be extracted automatically.`
                        }
                      />
                      <FormInput
                        type={inputTypes.CHECK}
                        name="useCartridgeCompression"
                        value={useCartridgeCompression}
                        isDisabled={!activeProfile.supportsZipPerRom}
                        onChange={handleCartridgeCompressionChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Use Disc Compression</FormLabel>
                      <FormInputHelpText
                        text={
                          activeProfile.supportsChdForOpticalDiscs ||
                          activeProfile.supportsRvzForGameCubeWii
                            ? `${
                                activeProfile.name
                              } supports compressed disc formats (${[
                                activeProfile.supportsChdForOpticalDiscs
                                  ? 'CHD'
                                  : '',
                                activeProfile.supportsRvzForGameCubeWii
                                  ? 'RVZ'
                                  : '',
                              ]
                                .filter(Boolean)
                                .join(' / ')}).`
                            : `Warning: ${activeProfile.name} requires uncompressed optical disc images (.cue/.bin or .iso) — CHD/RVZ files will be converted automatically.`
                        }
                      />
                      <FormInput
                        type={inputTypes.CHECK}
                        name="useDiscCompression"
                        value={useDiscCompression}
                        isDisabled={
                          !activeProfile.supportsChdForOpticalDiscs &&
                          !activeProfile.supportsRvzForGameCubeWii
                        }
                        onChange={handleDiscCompressionChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Copy BIOS Files</FormLabel>
                      <FormInputHelpText text="Copy and rename verified BIOS files into the target hardware's required BIOS directory" />
                      <FormInput
                        type={inputTypes.CHECK}
                        name="includeBios"
                        value={includeBios}
                        onChange={handleIncludeBiosChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Include &amp; Convert Save Files</FormLabel>
                      <FormInputHelpText text="Automatically convert and copy matching save files (.srm, .sav, .dsv, .eep, .sra, .fla, .gme, .mcr) for the target device (N64 byte-swap & packing, NDS .dsv footer strip, GBA/GBC RTC strip, Genesis 16-bit/8-bit, PS1 DexDrive)" />
                      <FormInput
                        type={inputTypes.CHECK}
                        name="includeSaves"
                        value={includeSaves}
                        onChange={handleIncludeSavesChange}
                      />
                    </FormRow>

                    {includeSaves ? (
                      <FormRow size={sizes.MEDIUM}>
                        <FormLabel>Additional Saves Source Folder</FormLabel>
                        <FormInputHelpText text="Optional folder containing emulator saves (Controllarr also checks next to each ROM and its /Saves subfolder)" />
                        <FormInput
                          type={inputTypes.PATH}
                          name="savesSourcePath"
                          value={savesSourcePath}
                          placeholder="D:\Emulation\Saves"
                          includeFiles={false}
                          onChange={handleSavesSourcePathChange}
                        />
                      </FormRow>
                    ) : null}
                  </FieldSet>

                  <FieldSet
                    legend="4. Destination SD Card / Export Path"
                    caption="Browse and select the mounted SD card root path or local export folder."
                  >
                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Destination Path</FormLabel>
                      <FormInputHelpText text="Mount point or directory where the hardware folder layout will be written (e.g. E:\\ or /mnt/sdcard)" />
                      <FormInput
                        type={inputTypes.PATH}
                        name="targetMountPath"
                        value={targetMountPath}
                        placeholder="E:\\ or /media/sdcard"
                        includeFiles={false}
                        onChange={handleTargetMountPathChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Overwrite Existing Files</FormLabel>
                      <FormInputHelpText text="Replace existing files on the destination SD card if they already exist" />
                      <FormInput
                        type={inputTypes.CHECK}
                        name="overwrite"
                        value={overwrite}
                        onChange={handleOverwriteChange}
                      />
                    </FormRow>

                    <div
                      style={{
                        marginTop: '14px',
                        padding: '12px 14px',
                        border: '1px solid var(--borderColor)',
                        borderRadius: '6px',
                        backgroundColor: 'var(--cardBackgroundColor)',
                      }}
                    >
                      <div
                        style={{
                          display: 'flex',
                          flexWrap: 'wrap',
                          alignItems: 'center',
                          justifyContent: 'space-between',
                          gap: '12px',
                        }}
                      >
                        <div>
                          <strong>Estimated Export Size:</strong>{' '}
                          {estimatedTotals.sizeBytes > 0
                            ? formatBytes(estimatedTotals.sizeBytes)
                            : '0 B'}{' '}
                          ({estimatedTotals.fileCount}{' '}
                          {estimatedTotals.fileCount === 1 ? 'file' : 'files'}{' '}
                          across {selectedPlatformEstimates.length}{' '}
                          {selectedPlatformEstimates.length === 1
                            ? 'platform'
                            : 'platforms'}
                          {' · '}
                          {EXPORT_FILTER_LABELS[exportFilter]}
                          {' · '}
                          {EXPORT_DEDUPLICATION_LABELS[deduplicationMode]})
                        </div>

                        {matchedTargetSpace ? (
                          <div>
                            <Icon name={icons.DRIVE} size={13} />{' '}
                            <strong>Target Free Space:</strong>{' '}
                            {formatBytes(matchedTargetSpace.freeSpace)}
                            {matchedTargetSpace.totalSpace
                              ? ` / ${formatBytes(
                                  matchedTargetSpace.totalSpace
                                )}`
                              : ''}{' '}
                            (<code>{matchedTargetSpace.path}</code>)
                          </div>
                        ) : null}
                      </div>

                      {matchedTargetSpace &&
                      !exceedsFreeSpace &&
                      estimatedTotals.sizeBytes > 0 ? (
                        <div
                          style={{
                            marginTop: '6px',
                            fontSize: '12px',
                            color: 'var(--textSecondaryColor)',
                          }}
                        >
                          Estimated free space remaining after export:{' '}
                          <strong>
                            {formatBytes(
                              matchedTargetSpace.freeSpace -
                                estimatedTotals.sizeBytes
                            )}
                          </strong>
                        </div>
                      ) : null}

                      {exceedsFreeSpace && matchedTargetSpace ? (
                        <div style={{ marginTop: '10px' }}>
                          <Alert kind={kinds.WARNING}>
                            Estimated export size (
                            {formatBytes(estimatedTotals.sizeBytes)}) exceeds
                            available free space (
                            {formatBytes(matchedTargetSpace.freeSpace)}) on{' '}
                            <code>{matchedTargetSpace.path}</code>. Deselect
                            platforms, enable compression, or choose a larger
                            destination drive.
                          </Alert>
                        </div>
                      ) : null}

                      <div style={{ marginTop: '10px' }}>
                        <Button
                          size={sizes.SMALL}
                          onPress={handleToggleDryRunPreview}
                        >
                          <Icon
                            name={
                              showDryRunPreview ? icons.COLLAPSE : icons.EXPAND
                            }
                            size={12}
                          />{' '}
                          {showDryRunPreview
                            ? 'Hide Dry-Run Folder Tree Preview'
                            : 'Show Dry-Run Folder Tree Preview'}
                        </Button>
                      </div>

                      {showDryRunPreview ? (
                        <div style={{ marginTop: '10px' }}>
                          {dryRunLines.length > 0 ? (
                            <pre
                              style={{
                                margin: 0,
                                padding: '10px 12px',
                                borderRadius: '4px',
                                border: '1px solid var(--borderColor)',
                                backgroundColor: 'var(--inputBackgroundColor)',
                                color: 'var(--textColor)',
                                fontSize: '12px',
                                lineHeight: 1.5,
                                overflowX: 'auto',
                              }}
                            >
                              {dryRunLines.join('\n')}
                            </pre>
                          ) : (
                            <div
                              style={{
                                fontSize: '12px',
                                color: 'var(--textSecondaryColor)',
                              }}
                            >
                              Select at least one platform to preview the
                              generated folder layout.
                            </div>
                          )}
                        </div>
                      ) : null}
                    </div>

                    <div style={{ marginTop: '16px' }}>
                      <SpinnerButton
                        kind={kinds.PRIMARY}
                        size={sizes.MEDIUM}
                        isSpinning={isExporting}
                        isDisabled={!canExport}
                        onPress={handleExportPress}
                      >
                        Export to SD Card
                      </SpinnerButton>
                    </div>
                  </FieldSet>
                </Form>
              ) : null}

              {exportError ? (
                <div style={{ marginTop: '16px' }}>
                  <Alert kind={kinds.DANGER}>
                    Export failed. Verify the destination path is writable and
                    try again.
                  </Alert>
                </div>
              ) : null}

              {isExportSuccess && exportResult ? (
                <div style={{ marginTop: '16px' }}>
                  <Alert kind={kinds.SUCCESS}>
                    Exported {exportResult.exportedCount}{' '}
                    {exportResult.exportedCount === 1 ? 'file' : 'files'} to{' '}
                    <code>{exportResult.targetMountPath}</code>
                    {exportResult.exportedSaveCount
                      ? ` (plus ${
                          exportResult.exportedSaveCount
                        } save file(s), ${
                          exportResult.convertedSaveCount ?? 0
                        } converted)`
                      : null}
                    .
                  </Alert>
                </div>
              ) : null}
            </>
          ) : null}

          <div style={{ display: activeTab === 'savesync' ? 'block' : 'none' }}>
            <Form>
              <FieldSet legend="Save-File & Memory-Card Backup Sync (.srm / .sav / .mcr)">
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Hardware Preset</FormLabel>
                  <FormInputHelpText text="Select your device or frontend save folder layout" />
                  <select
                    className={SelectInputStyle.select}
                    value={savePreset}
                    onChange={handleSavePresetChange}
                  >
                    {savePresets.map((p) => (
                      <option key={p.key} value={p.key}>
                        {p.name}
                      </option>
                    ))}
                  </select>
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Device / SD Mount Path</FormLabel>
                  <FormInputHelpText text="Root mount path of your handheld SD card, MiSTer share, or saves folder" />
                  <FormInput
                    type={inputTypes.PATH}
                    name="saveSourcePath"
                    value={saveSourcePath}
                    placeholder="E:\ or /media/sdcard"
                    includeFiles={false}
                    onChange={handleSaveSourcePathChange}
                  />
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Save Backup Folder</FormLabel>
                  <FormInputHelpText text="Local or NAS folder where Controllarr stores versioned save backups" />
                  <FormInput
                    type={inputTypes.PATH}
                    name="saveBackupPath"
                    value={saveBackupPath}
                    placeholder="D:\Emulation\SaveBackups"
                    includeFiles={false}
                    onChange={handleSaveBackupPathChange}
                  />
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Sync Direction</FormLabel>
                  <FormInputHelpText text="Backup copies newer saves from device to backup; Restore copies newer saves back to device; Two-Way keeps newest on both sides" />
                  <select
                    className={SelectInputStyle.select}
                    value={saveDirection}
                    onChange={handleSaveDirectionChange}
                  >
                    <option value="0">Backup (Device → Backup)</option>
                    <option value="1">Restore (Backup → Device)</option>
                    <option value="2">Two-Way Sync (Newest Wins)</option>
                  </select>
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Keep .bak Before Overwrite</FormLabel>
                  <FormInputHelpText text="Preserve a timestamped .bak copy before overwriting an older save file" />
                  <FormInput
                    type={inputTypes.CHECK}
                    name="keepPreviousBackup"
                    value={keepPreviousBackup}
                    onChange={handleKeepPreviousBackupChange}
                  />
                </FormRow>

                <div
                  style={{ display: 'flex', gap: '12px', marginTop: '16px' }}
                >
                  <SpinnerButton
                    kind={kinds.DEFAULT}
                    size={sizes.MEDIUM}
                    isSpinning={isScanningSaves}
                    isDisabled={
                      !saveSourcePath.trim() ||
                      !saveBackupPath.trim() ||
                      isScanningSaves ||
                      isSyncingSaves
                    }
                    onPress={handleScanSavesPress}
                  >
                    Scan Saves
                  </SpinnerButton>

                  <SpinnerButton
                    kind={kinds.PRIMARY}
                    size={sizes.MEDIUM}
                    isSpinning={isSyncingSaves}
                    isDisabled={
                      !saveSourcePath.trim() ||
                      !saveBackupPath.trim() ||
                      isScanningSaves ||
                      isSyncingSaves
                    }
                    onPress={handleSyncSavesPress}
                  >
                    Sync Saves
                  </SpinnerButton>
                </div>
              </FieldSet>
            </Form>

            {saveScanError || saveSyncError ? (
              <div style={{ marginTop: '12px' }}>
                <Alert kind={kinds.DANGER}>
                  Save sync operation failed. Verify both paths are valid and
                  accessible.
                </Alert>
              </div>
            ) : null}

            {saveScanResult ? (
              <div style={{ marginTop: '12px' }}>
                <Alert kind={kinds.INFO}>
                  Found {saveScanResult.totalCount} save file(s):{' '}
                  {saveScanResult.newCount} new, {saveScanResult.updatedCount}{' '}
                  updated, {saveScanResult.inSyncCount} already in sync.
                </Alert>
              </div>
            ) : null}

            {saveSyncResult ? (
              <div style={{ marginTop: '12px' }}>
                <Alert kind={kinds.SUCCESS}>
                  Sync complete: {saveSyncResult.copiedToBackupCount} backed up,{' '}
                  {saveSyncResult.restoredToDeviceCount} restored,{' '}
                  {saveSyncResult.skippedCount} skipped,{' '}
                  {saveSyncResult.backedUpPreviousCount} .bak snapshot(s)
                  created.
                </Alert>
              </div>
            ) : null}
          </div>
          {activeTab === 'export' ? null : null}
        </div>
      </PageContentBody>
    </PageContent>
  );
}

export default ExportToSdPage;
