export interface DatDatabaseSummary {
  id: number;
  name: string;
  sourceType: string;
  category?: string;
  version?: string;
  entryCount: number;
  createdAt?: string;
}

export interface DatVerificationMatrixRow {
  platformKey: string;
  platformSlug: string;
  platformName: string;
  inLibrary: boolean;
  hasNoIntro: boolean;
  hasRedump: boolean;
  hasSmdb: boolean;
  hasTosec: boolean;
  supplementalSources: string[];
  databases: DatDatabaseSummary[];
  totalEntries: number;
  crc32Count: number;
  md5Count: number;
  sha1Count: number;
  sha256Count: number;
  chdSha1Count: number;
  lastUpdatedUtc?: string;
}

export interface DatVerificationMatrix {
  cachedPlatformCount: number;
  totalDatabases: number;
  totalVerifiedEntries: number;
  totalCrc32: number;
  totalMd5: number;
  totalSha1: number;
  totalSha256: number;
  totalChdSha1: number;
  rows: DatVerificationMatrixRow[];
}

export interface DatVerificationEntrySample {
  id: number;
  gameName: string;
  romName: string;
  region?: string;
  size: number;
  sourceDatabase: string;
  crc32?: string;
  md5?: string;
  sha1?: string;
  sha256?: string;
  chdSha1?: string;
}

export interface DatFileRecord {
  id: number;
  name: string;
  description?: string;
  version?: string;
  author?: string;
  category?: string;
}

export interface DatImportRequest {
  filePath?: string;
  fileName?: string;
  content?: string;
  format?: string;
}

export interface DatImportResult {
  datFile?: DatFileRecord;
  entryCount: number;
}

export interface DatCatalogSyncResult {
  platformsSynced: number;
  totalEntriesSynced: number;
  syncedPlatformNames?: string[];
}

export interface MetadataScraperConfig {
  id: string;
  name: string;
  description: string;
  requiresCredentials: boolean;
  enabled: boolean;
  priority: number;
  username: string;
  password: string;
  devId: string;
  devPassword: string;
  clientId: string;
  clientSecret: string;
  apiKey: string;
  publishingMetadata: boolean;
  boxArt2d: boolean;
  boxArt3d: boolean;
  screenshots: boolean;
  titleScreens: boolean;
  clearLogos: boolean;
  videoPreviews: boolean;
  manualsPdf: boolean;
  cooldownRemainingSeconds?: number;
  cooldownReason?: string;
  quotaSummary?: string;
}

export interface MetadataScraperTestResult {
  success: boolean;
  message: string;
  quotaSummary?: string;
}

export interface UnifiedMetadataSettings {
  generateGamelistXml: boolean;
  scrapers: MetadataScraperConfig[];
}

export const STORAGE_KEY = 'controllarr_unified_metadata_settings_v2';

export const DEFAULT_SCRAPERS: MetadataScraperConfig[] = [
  {
    id: 'mister_manuals_artwork',
    name: 'MiSTer Update_All (ManualsDB & ArtworkDB)',
    description:
      'Keyless community PDF manuals (ajgowans / Moondandy on Archive.org) and 2D/3D box art, screenshots, and title screens (chipster6502)',
    requiresCredentials: false,
    enabled: true,
    priority: 1,
    username: '',
    password: '',
    devId: '',
    devPassword: '',
    clientId: '',
    clientSecret: '',
    apiKey: '',
    publishingMetadata: false,
    boxArt2d: true,
    boxArt3d: true,
    screenshots: true,
    titleScreens: true,
    clearLogos: false,
    videoPreviews: false,
    manualsPdf: true,
  },
  {
    id: 'screenscraper',
    name: 'ScreenScraper.fr',
    description:
      'Comprehensive retro artwork, 3D box renders, clear logos, gameplay video snaps (.mp4), and PDF manuals',
    requiresCredentials: true,
    enabled: false,
    priority: 2,
    username: '',
    password: '',
    devId: '',
    devPassword: '',
    clientId: '',
    clientSecret: '',
    apiKey: '',
    publishingMetadata: true,
    boxArt2d: true,
    boxArt3d: true,
    screenshots: true,
    titleScreens: true,
    clearLogos: true,
    videoPreviews: false,
    manualsPdf: false,
  },
  {
    id: 'igdb',
    name: 'IGDB (Twitch Developer API)',
    description:
      'Rich game synopses, developer/publisher history, release dates, genres, cover art, and screenshots',
    requiresCredentials: true,
    enabled: false,
    priority: 3,
    username: '',
    password: '',
    devId: '',
    devPassword: '',
    clientId: '',
    clientSecret: '',
    apiKey: '',
    publishingMetadata: true,
    boxArt2d: true,
    boxArt3d: false,
    screenshots: true,
    titleScreens: false,
    clearLogos: true,
    videoPreviews: false,
    manualsPdf: false,
  },
  {
    id: 'thegamesdb',
    name: 'TheGamesDB (TGDB)',
    description:
      'Community console database with regional box art, fanart, clear logos, and release metadata',
    requiresCredentials: true,
    enabled: false,
    priority: 4,
    username: '',
    password: '',
    devId: '',
    devPassword: '',
    clientId: '',
    clientSecret: '',
    apiKey: '',
    publishingMetadata: true,
    boxArt2d: true,
    boxArt3d: false,
    screenshots: true,
    titleScreens: true,
    clearLogos: true,
    videoPreviews: false,
    manualsPdf: false,
  },
  {
    id: 'libretro_launchbox',
    name: 'Libretro Thumbnails & LaunchBox Community DB',
    description:
      'Keyless public CDN for Named_Boxarts, Named_Snaps, Named_Titles, and LaunchBox community metadata',
    requiresCredentials: false,
    enabled: true,
    priority: 5,
    username: '',
    password: '',
    devId: '',
    devPassword: '',
    clientId: '',
    clientSecret: '',
    apiKey: '',
    publishingMetadata: true,
    boxArt2d: true,
    boxArt3d: false,
    screenshots: true,
    titleScreens: true,
    clearLogos: true,
    videoPreviews: false,
    manualsPdf: false,
  },
];

export const DEFAULT_SETTINGS: UnifiedMetadataSettings = {
  generateGamelistXml: true,
  scrapers: DEFAULT_SCRAPERS,
};

export function mergeWithDefaults(
  raw?: Partial<UnifiedMetadataSettings> | null
): UnifiedMetadataSettings {
  if (!raw) {
    return DEFAULT_SETTINGS;
  }

  const mergedScrapers = DEFAULT_SCRAPERS.map((def) => {
    const found = Array.isArray(raw.scrapers)
      ? raw.scrapers.find((s) => s.id === def.id)
      : undefined;
    return found ? { ...def, ...found } : def;
  });

  return {
    generateGamelistXml:
      raw.generateGamelistXml ?? DEFAULT_SETTINGS.generateGamelistXml,
    scrapers: mergedScrapers,
  };
}

export function loadLocalMetadataSettings(): UnifiedMetadataSettings {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);

    if (!raw) {
      return DEFAULT_SETTINGS;
    }

    return mergeWithDefaults(
      JSON.parse(raw) as Partial<UnifiedMetadataSettings>
    );
  } catch {
    return DEFAULT_SETTINGS;
  }
}

export function getEnabledAssetLabels(
  scraper: MetadataScraperConfig
): string[] {
  const labels: string[] = [];

  if (scraper.publishingMetadata) {
    labels.push('Metadata');
  }

  if (scraper.boxArt2d) {
    labels.push('2D Box');
  }

  if (scraper.boxArt3d) {
    labels.push('3D Box');
  }

  if (scraper.screenshots) {
    labels.push('Screenshots');
  }

  if (scraper.titleScreens) {
    labels.push('Title Screens');
  }

  if (scraper.clearLogos) {
    labels.push('Clear Logos');
  }

  if (scraper.videoPreviews) {
    labels.push('Videos');
  }

  if (scraper.manualsPdf) {
    labels.push('Manuals');
  }

  return labels;
}

export function formatCooldownDuration(totalSeconds: number): string {
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);

  if (hours > 0) {
    return `${hours}h ${minutes}m`;
  }

  if (minutes > 0) {
    return `${minutes}m`;
  }

  return `${totalSeconds}s`;
}
