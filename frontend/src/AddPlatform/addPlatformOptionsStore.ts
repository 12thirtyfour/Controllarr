import { createOptionsStore } from 'Helpers/Hooks/useOptionsStore';
import Language from 'Language/Language';
import { usePreferredMetadataLanguage } from 'Language/useLanguages';
import { SeriesMonitor, SeriesType } from 'Platform/Platform';

export interface PlatformRegionItem {
  id: number;
  label: string;
  description: string;
}

export const DEFAULT_REGION_ORDER: number[] = [
  -1, 1, 2, 3, 4, 0, 5, 9, 6, 7, 8,
];

export const PLATFORM_REGION_ITEMS: PlatformRegionItem[] = [
  {
    id: -1,
    label: 'BIOS',
    description: 'System firmwares, boot ROMs & verification matrix',
  },
  {
    id: 1,
    label: 'US',
    description: 'North America, World & US-compatible retail releases',
  },
  {
    id: 2,
    label: 'EUR',
    description: 'Europe & PAL retail releases',
  },
  {
    id: 3,
    label: 'JPN',
    description: 'Japan retail releases (e.g. Famicom, Mega Drive)',
  },
  {
    id: 4,
    label: 'Other Regions',
    description:
      'Australia, Brazil, Canada, Korea, China, Taiwan, Asia & other exclusive retail releases',
  },
  {
    id: 0,
    label: 'Unlicensed',
    description: 'Unlicensed commercial & historical releases',
  },
  {
    id: 5,
    label: 'Aftermarket & Homebrew',
    description: 'Modern aftermarket indie & community homebrew releases',
  },
  {
    id: 9,
    label: 'Translations',
    description: 'Fan translations & localization patches',
  },
  {
    id: 6,
    label: 'ROM Hacks',
    description: 'Community ROM hacks & gameplay mods',
  },
  {
    id: 7,
    label: 'Utilities',
    description:
      'Diagnostic carts, service discs, cheat/enhancer utilities & test suites',
  },
  {
    id: 8,
    label: 'Miscellaneous',
    description:
      'Magazine cover discs, book companion discs, digital magazines, sampler discs & GBA Video carts',
  },
];

export function normalizeRegionOrder(order?: number[]): number[] {
  const result: number[] = [];
  const validIds = new Set(DEFAULT_REGION_ORDER);

  if (Array.isArray(order)) {
    for (const id of order) {
      const num = Number(id);

      if (validIds.has(num) && !result.includes(num)) {
        result.push(num);
      }
    }
  }

  for (const id of DEFAULT_REGION_ORDER) {
    if (!result.includes(id)) {
      result.push(id);
    }
  }

  return result;
}

export function parseHiddenRegions(raw?: string | number[] | null): number[] {
  const validIds = new Set(DEFAULT_REGION_ORDER);
  const result = new Set<number>();

  let tokens: number[] = [];

  if (Array.isArray(raw)) {
    tokens = raw.map((id) => Number(id));
  } else if (typeof raw === 'string') {
    tokens = raw
      .split(',')
      .map((token) => token.trim())
      .filter(Boolean)
      .map((token) => Number(token));
  }

  for (const num of tokens) {
    if (Number.isFinite(num)) {
      const canonical = num === 99 ? -1 : num;

      if (validIds.has(canonical)) {
        result.add(canonical);
      }
    }
  }

  return Array.from(result).sort((a, b) => a - b);
}

export function serializeHiddenRegions(ids: number[]): string {
  return parseHiddenRegions(ids).join(',');
}

export interface AddPlatformOptions {
  rootFolderPath: string;
  importMode?: string;
  language: Language | null;
  monitor: SeriesMonitor;
  qualityProfileId: number;
  seriesType: SeriesType;
  regionFolder: boolean;
  collectionStrategy: string;
  revisionPreference: string;
  encryptionPreference: string;
  pinnedVersion: string;
  enableCompression: boolean;
  preferEncryptedRoms: boolean;
  trackUnlicensed: boolean;
  trackHomebrew: boolean;
  trackAftermarket: boolean;
  trackRomHacks: boolean;
  trackTranslations: boolean;
  regionOrder?: number[];
  searchForMissingGames: boolean;
  searchForCutoffUnmetGames: boolean;
  tags: number[];
}

const { useOptions, useOption, setOption } =
  createOptionsStore<AddPlatformOptions>('add_series_options', () => {
    return {
      rootFolderPath: '',
      importMode: 'move',
      language: null,
      monitor: 'none',
      qualityProfileId: 1,
      seriesType: 'standard',
      regionFolder: true,
      collectionStrategy: 'oneGameOneRom',
      revisionPreference: 'latestRevision',
      encryptionPreference: 'notEncrypted',
      pinnedVersion: '',
      enableCompression: true,
      preferEncryptedRoms: false,
      trackUnlicensed: false,
      trackHomebrew: false,
      trackAftermarket: false,
      trackRomHacks: false,
      trackTranslations: false,
      regionOrder: DEFAULT_REGION_ORDER,
      searchForMissingGames: false,
      searchForCutoffUnmetGames: false,
      tags: [],
    };
  });

export const useAddPlatformOptions = useOptions;
export const useAddPlatformOption = useOption;
export const setAddPlatformOption = setOption;

export const useAddPlatformLanguage = () => {
  const language = useAddPlatformOption('language');
  const preferredLanguage = usePreferredMetadataLanguage();

  return language ?? preferredLanguage;
};
