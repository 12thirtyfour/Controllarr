import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import SettingsCard from 'Components/SettingsCard/SettingsCard';
import settingsCardStyles from 'Components/SettingsCard/SettingsCard.module.css';
import SettingsCardStatus from 'Components/SettingsCard/SettingsCardStatus';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { inputTypes, kinds, sizes } from 'Helpers/Props';
import settingsStyles from 'Settings/Settings.module.css';
import SettingsPage from 'Settings/SettingsPage';
import { InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import styles from './MetadataSettings.module.css';

interface DatDatabaseSummary {
  id: number;
  name: string;
  sourceType: string;
  category?: string;
  version?: string;
  entryCount: number;
  createdAt?: string;
}

interface DatVerificationMatrixRow {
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

interface DatVerificationMatrix {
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

interface DatVerificationEntrySample {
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

interface DatFileRecord {
  id: number;
  name: string;
  description?: string;
  version?: string;
  author?: string;
  category?: string;
}

interface DatImportRequest {
  filePath?: string;
  fileName?: string;
  content?: string;
  format?: string;
}

interface DatImportResult {
  datFile?: DatFileRecord;
  entryCount: number;
}

interface DatCatalogSyncResult {
  platformsSynced: number;
  totalEntriesSynced: number;
  syncedPlatformNames?: string[];
}

interface MetadataScraperConfig {
  id: string;
  name: string;
  description: string;
  requiresCredentials: boolean;
  enabled: boolean;
  priority: number;
  username: string;
  password: string;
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

interface MetadataScraperTestResult {
  success: boolean;
  message: string;
  quotaSummary?: string;
}

interface UnifiedMetadataSettings {
  generateGamelistXml: boolean;
  scrapers: MetadataScraperConfig[];
}

const STORAGE_KEY = 'controllarr_unified_metadata_settings_v2';

const DEFAULT_SCRAPERS: MetadataScraperConfig[] = [
  {
    id: 'screenscraper',
    name: 'ScreenScraper.fr',
    description:
      'Comprehensive retro artwork, 3D box renders, clear logos, gameplay video snaps (.mp4), and PDF manuals',
    requiresCredentials: true,
    enabled: false,
    priority: 1,
    username: '',
    password: '',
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
    priority: 2,
    username: '',
    password: '',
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
    priority: 3,
    username: '',
    password: '',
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
    priority: 4,
    username: '',
    password: '',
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

const DEFAULT_SETTINGS: UnifiedMetadataSettings = {
  generateGamelistXml: true,
  scrapers: DEFAULT_SCRAPERS,
};

function mergeWithDefaults(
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

function loadLocalMetadataSettings(): UnifiedMetadataSettings {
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

function getEnabledAssetLabels(scraper: MetadataScraperConfig): string[] {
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

function formatCooldownDuration(totalSeconds: number): string {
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

function ScraperSettingsCard({
  scraper,
  onSelect,
}: {
  scraper: MetadataScraperConfig;
  onSelect: (id: string) => void;
}) {
  const handlePress = useCallback(() => {
    onSelect(scraper.id);
  }, [onSelect, scraper.id]);

  const assetLabels = getEnabledAssetLabels(scraper);

  return (
    <SettingsCard
      name={scraper.name}
      aria-label={`Edit ${scraper.name}`}
      onPress={handlePress}
    >
      <SettingsCardStatus
        dot={scraper.enabled ? 'active' : 'muted'}
        segments={[
          translate(scraper.enabled ? 'Enabled' : 'Disabled'),
          `Priority: ${scraper.priority}`,
        ]}
      />

      <div className={settingsCardStyles.labels}>
        {scraper.cooldownRemainingSeconds &&
        scraper.cooldownRemainingSeconds > 0 ? (
          <Label
            kind={kinds.WARNING}
            size={sizes.SMALL}
            title={scraper.cooldownReason || undefined}
          >
            {`Cooldown: ${formatCooldownDuration(scraper.cooldownRemainingSeconds)}`}
          </Label>
        ) : null}
        {scraper.quotaSummary ? (
          <Label kind={kinds.INFO} size={sizes.SMALL}>
            {scraper.quotaSummary}
          </Label>
        ) : null}
        {assetLabels.map((lbl) => (
          <Label
            key={lbl}
            kind={scraper.enabled ? kinds.PRIMARY : kinds.DEFAULT}
            size={sizes.SMALL}
          >
            {lbl}
          </Label>
        ))}
      </div>
    </SettingsCard>
  );
}

function MetadataSettings() {
  const [settings, setSettings] = useState<UnifiedMetadataSettings>(
    loadLocalMetadataSettings
  );
  const [hasPendingChanges, setHasPendingChanges] = useState(false);
  const hasPendingChangesRef = useRef(false);
  hasPendingChangesRef.current = hasPendingChanges;
  const [savedNotice, setSavedNotice] = useState(false);
  const [editingScraperId, setEditingScraperId] = useState<string | null>(null);
  const [scraperTestResult, setScraperTestResult] =
    useState<MetadataScraperTestResult | null>(null);
  const [datServerPath, setDatServerPath] = useState('');
  const [datImportStatus, setDatImportStatus] = useState<string | null>(null);
  const [matrixFilter, setMatrixFilter] = useState('');
  const [libraryOnlyFilter, setLibraryOnlyFilter] = useState(false);
  const [expandedPlatformKey, setExpandedPlatformKey] = useState<string | null>(
    null
  );
  const [entryQuery, setEntryQuery] = useState('');

  const { data: serverSettings } = useApiQuery<UnifiedMetadataSettings>({
    path: '/gamemetadata/settings',
  });

  const {
    data: verificationMatrix,
    isFetching: isLoadingMatrix,
    refetch: refetchMatrix,
  } = useApiQuery<DatVerificationMatrix>({
    path: '/gamemetadata/dats/matrix',
  });

  const { data: inspectedEntries, isFetching: isLoadingEntries } = useApiQuery<
    DatVerificationEntrySample[]
  >({
    path: '/gamemetadata/dats/entries',
    queryParams: {
      platformKey: expandedPlatformKey ?? '',
      query: entryQuery.trim(),
      limit: 25,
    },
    queryOptions: {
      enabled: Boolean(expandedPlatformKey),
    },
  });

  useEffect(() => {
    if (serverSettings && !hasPendingChangesRef.current) {
      const merged = mergeWithDefaults(serverSettings);
      setSettings(merged);

      try {
        window.localStorage.setItem(STORAGE_KEY, JSON.stringify(merged));
      } catch {
        // Ignore storage quota errors
      }
    }
  }, [serverSettings]);

  const { mutate: saveToServer } = useApiMutation<
    UnifiedMetadataSettings,
    UnifiedMetadataSettings
  >({
    path: '/gamemetadata/settings',
    method: 'POST',
    mutationOptions: {
      onSuccess: (saved) => {
        const merged = mergeWithDefaults(saved);
        setSettings(merged);

        try {
          window.localStorage.setItem(STORAGE_KEY, JSON.stringify(merged));
        } catch {
          // Ignore storage quota errors
        }

        setHasPendingChanges(false);
        setSavedNotice(true);
      },
    },
  });

  const { mutate: testScraperConnection, isPending: isTestingScraper } =
    useApiMutation<MetadataScraperTestResult, MetadataScraperConfig>({
      path: '/gamemetadata/scrapers/test',
      method: 'POST',
      mutationOptions: {
        onSuccess: (result, testedScraper) => {
          setScraperTestResult(result);
          if (result.quotaSummary) {
            setSettings((prev) => ({
              ...prev,
              scrapers: prev.scrapers.map((s) =>
                s.id === testedScraper.id
                  ? { ...s, quotaSummary: result.quotaSummary }
                  : s
              ),
            }));
          }
        },
        onError: () => {
          setScraperTestResult({
            success: false,
            message: 'Failed to contact server to test scraper connection.',
          });
        },
      },
    });

  const { mutate: importDatCatalog, isPending: isImportingDat } =
    useApiMutation<DatImportResult, DatImportRequest>({
      path: '/gamemetadata/dats/import',
      method: 'POST',
      mutationOptions: {
        onSuccess: (result) => {
          setDatImportStatus(
            `Imported ${result.datFile?.name ?? 'catalog'} (${
              result.entryCount
            } verified ROM entries cached and cross-referenced).`
          );
          setDatServerPath('');
          refetchMatrix();
        },
        onError: () => {
          setDatImportStatus(
            'Unable to parse or import the specified DAT/SMDB file. Verify the path and format (.dat XML/ClrMamePro or .txt/.smdb).'
          );
        },
      },
    });

  const { mutate: syncOnlineDatCatalogs, isPending: isSyncingOnlineDats } =
    useApiMutation<DatCatalogSyncResult, Record<string, never>>({
      path: '/gamemetadata/dats/sync',
      method: 'POST',
      mutationOptions: {
        onSuccess: (result) => {
          setDatImportStatus(
            `Synced online No-Intro / Redump / TOSEC / SmokeMonster SMDB catalogs across ${result.platformsSynced} library platform(s) (${result.totalEntriesSynced} verified ROM entries refreshed).`
          );
          refetchMatrix();
        },
        onError: () => {
          setDatImportStatus(
            'Online DAT catalog sync encountered an error. Check network connectivity.'
          );
        },
      },
    });

  const persistSettings = useCallback(
    (nextSettings: UnifiedMetadataSettings) => {
      try {
        window.localStorage.setItem(STORAGE_KEY, JSON.stringify(nextSettings));
      } catch {
        // Ignore storage quota errors
      }

      saveToServer(nextSettings);
    },
    [saveToServer]
  );

  const updateScraperField = useCallback(
    <K extends keyof MetadataScraperConfig>(
      scraperId: string,
      field: K,
      value: MetadataScraperConfig[K]
    ) => {
      setSettings((prev) => ({
        ...prev,
        scrapers: prev.scrapers.map((s) =>
          s.id === scraperId ? { ...s, [field]: value } : s
        ),
      }));
      setHasPendingChanges(true);
      setSavedNotice(false);
    },
    []
  );

  const handleGamelistToggle = useCallback(
    ({ value }: InputChanged<boolean>) => {
      setSettings((prev) => ({
        ...prev,
        generateGamelistXml: Boolean(value),
      }));
      setHasPendingChanges(true);
      setSavedNotice(false);
    },
    []
  );

  const handleSavePress = useCallback(() => {
    persistSettings(settings);
  }, [persistSettings, settings]);

  const handleModalSavePress = useCallback(() => {
    persistSettings(settings);
    setEditingScraperId(null);
    setScraperTestResult(null);
  }, [persistSettings, settings]);

  const handleCloseScraperModal = useCallback(() => {
    setEditingScraperId(null);
    setScraperTestResult(null);
  }, []);

  const handleScraperFieldChange = useCallback(
    ({ name, value }: InputChanged) => {
      if (!editingScraperId) {
        return;
      }

      const field = name.slice(
        editingScraperId.length + 1
      ) as keyof MetadataScraperConfig;

      if (field === 'priority') {
        updateScraperField(
          editingScraperId,
          field,
          Math.max(1, Number(value) || 1)
        );
      } else if (
        field === 'username' ||
        field === 'password' ||
        field === 'clientId' ||
        field === 'clientSecret' ||
        field === 'apiKey'
      ) {
        updateScraperField(editingScraperId, field, String(value ?? ''));
      } else {
        updateScraperField(
          editingScraperId,
          field as
            | 'enabled'
            | 'publishingMetadata'
            | 'boxArt2d'
            | 'boxArt3d'
            | 'screenshots'
            | 'titleScreens'
            | 'clearLogos'
            | 'videoPreviews'
            | 'manualsPdf',
          Boolean(value)
        );
      }
    },
    [editingScraperId, updateScraperField]
  );

  const handleDatPathChange = useCallback(({ value }: InputChanged<string>) => {
    setDatServerPath(value ?? '');
  }, []);

  const handleImportServerPathPress = useCallback(() => {
    if (!datServerPath.trim()) {
      return;
    }

    importDatCatalog({
      filePath: datServerPath.trim(),
    });
  }, [datServerPath, importDatCatalog]);

  const handleLocalFileChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      const file = event.target.files?.[0];

      if (!file) {
        return;
      }

      const reader = new FileReader();

      reader.onload = () => {
        const text = typeof reader.result === 'string' ? reader.result : '';

        if (text) {
          importDatCatalog({
            fileName: file.name,
            content: text,
          });
        }
      };

      reader.readAsText(file);
      event.target.value = '';
    },
    [importDatCatalog]
  );

  const handleSyncOnlineDatsPress = useCallback(() => {
    syncOnlineDatCatalogs({});
  }, [syncOnlineDatCatalogs]);

  const handleMatrixFilterChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      setMatrixFilter(event.target.value);
    },
    []
  );

  const handleLibraryOnlyToggle = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      setLibraryOnlyFilter(event.target.checked);
    },
    []
  );

  const handleEntryQueryChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      setEntryQuery(event.target.value);
    },
    []
  );

  const handleTogglePlatformRow = useCallback((platformKey: string) => {
    setExpandedPlatformKey((prev) =>
      prev === platformKey ? null : platformKey
    );
    setEntryQuery('');
  }, []);

  const filteredMatrixRows = useMemo(() => {
    const rows = verificationMatrix?.rows ?? [];
    const normalizedFilter = matrixFilter.trim().toLowerCase();

    return rows.filter((row) => {
      if (libraryOnlyFilter && !row.inLibrary) {
        return false;
      }

      if (!normalizedFilter) {
        return true;
      }

      if (
        row.platformName.toLowerCase().includes(normalizedFilter) ||
        row.platformSlug.toLowerCase().includes(normalizedFilter)
      ) {
        return true;
      }

      return (
        row.supplementalSources.some((s) =>
          s.toLowerCase().includes(normalizedFilter)
        ) ||
        row.databases.some((d) =>
          d.name.toLowerCase().includes(normalizedFilter)
        )
      );
    });
  }, [verificationMatrix, matrixFilter, libraryOnlyFilter]);

  const hasLibraryPlatforms = useMemo(
    () => (verificationMatrix?.rows ?? []).some((r) => r.inLibrary),
    [verificationMatrix]
  );

  const activeChecksumSummary = useMemo(() => {
    if (!verificationMatrix) {
      return '';
    }

    const active: string[] = [];
    if (verificationMatrix.totalCrc32 > 0) active.push('CRC32');
    if (verificationMatrix.totalMd5 > 0) active.push('MD5');
    if (verificationMatrix.totalSha1 > 0) active.push('SHA-1');
    if (verificationMatrix.totalSha256 > 0) active.push('SHA-256');
    if (verificationMatrix.totalChdSha1 > 0) active.push('CHD-SHA1');
    return active.join(' · ') || 'None cached yet';
  }, [verificationMatrix]);

  const sortedScrapers = [...settings.scrapers].sort(
    (a, b) => a.priority - b.priority
  );

  const editingScraper =
    settings.scrapers.find((s) => s.id === editingScraperId) ?? null;

  return (
    <SettingsPage
      title={translate('MetadataSettings')}
      showSave={true}
      hasPendingChanges={hasPendingChanges}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Settings')}
            title={translate('Metadata')}
          />

          {savedNotice ? (
            <Alert kind={kinds.SUCCESS}>
              Metadata scrapers, priorities, rate-limit fail-safes, and asset
              preferences saved.
            </Alert>
          ) : null}

          <FieldSet
            legend="Metadata & Artwork Scrapers"
            caption="Click any scraper card below to configure credentials, priority order (1 = highest), API rate-limit fail-safes, and artwork types. Controllarr cascades through enabled scrapers in priority order without overwriting existing files."
          >
            <div className={settingsCardStyles.grid}>
              {sortedScrapers.map((scraper) => (
                <ScraperSettingsCard
                  key={scraper.id}
                  scraper={scraper}
                  onSelect={setEditingScraperId}
                />
              ))}
            </div>
          </FieldSet>

          <Form>
            <FieldSet
              legend="Emulation Frontend Manifest & Export Integration"
              caption="Save downloaded artwork and gamelist.xml inside each platform folder (<Platform>/media/<type>/ and <Platform>/gamelist.xml) for seamless SD card and flash-cart export"
            >
              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Generate EmulationStation gamelist.xml</FormLabel>
                <FormInputHelpText text="Write and update gamelist.xml inside each platform folder referencing ./media/box2d, ./media/marquee, ./media/videos, and ./media/manuals for ES-DE, Batocera, Knulli, OnionOS, and RetroBat" />
                <CheckInput
                  name="generateGamelistXml"
                  value={settings.generateGamelistXml}
                  onChange={handleGamelistToggle}
                />
              </FormRow>
            </FieldSet>

            <FieldSet
              legend="Cross-Referenced ROM & Verification Databases (Always Active)"
              caption="No-Intro, Redump, TOSEC, and SmokeMonster HTGDB/SMDB databases are maintained separately for easy updates and automatically cross-referenced to populate platform libraries without duplicates and verify ROM hashes (CRC32, MD5, SHA-1, SHA-256) on download and manual import."
            >
              {datImportStatus ? (
                <Alert kind={kinds.INFO}>{datImportStatus}</Alert>
              ) : null}

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Active Verification Databases</FormLabel>
                <FormInputHelpText text="Separate databases cross-referenced by cryptographic hash and canonical release key so updates never create duplicates" />
                <div>
                  <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
                    No-Intro
                  </Label>{' '}
                  <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
                    Redump
                  </Label>{' '}
                  <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
                    TOSEC
                  </Label>{' '}
                  <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
                    SmokeMonster HTGDB / SMDB
                  </Label>
                </div>
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Upload Local DAT or SMDB Update</FormLabel>
                <FormInputHelpText text="Select a .dat, .xml, .txt, or .smdb file to add or update that specific catalog in the cross-referenced database" />
                <input
                  type="file"
                  accept=".dat,.xml,.txt,.smdb"
                  disabled={isImportingDat}
                  onChange={handleLocalFileChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Or Import DAT / SMDB from Server Path</FormLabel>
                <FormInputHelpText text="Full server path to a local No-Intro, Redump, TOSEC (.dat / .xml) or SmokeMonster (.txt / .smdb) file" />
                <FormInput
                  type={inputTypes.TEXT}
                  name="datServerPath"
                  value={datServerPath}
                  placeholder="/path/to/Nintendo - Super Nintendo Entertainment System.dat"
                  onChange={handleDatPathChange}
                />
                <div style={{ marginTop: '8px', display: 'flex', gap: '8px' }}>
                  <Button
                    kind={kinds.PRIMARY}
                    size={sizes.SMALL}
                    isDisabled={isImportingDat || !datServerPath.trim()}
                    onPress={handleImportServerPathPress}
                  >
                    {isImportingDat ? 'Importing...' : 'Import Server File'}
                  </Button>
                  <Button
                    kind={kinds.DEFAULT}
                    size={sizes.SMALL}
                    isDisabled={isSyncingOnlineDats}
                    onPress={handleSyncOnlineDatsPress}
                  >
                    {isSyncingOnlineDats
                      ? 'Syncing Online Catalogs...'
                      : 'Sync Online DAT & SMDB Catalogs Now (Daily Scheduled)'}
                  </Button>
                </div>
              </FormRow>

              <div className={styles.matrixWrapper}>
                <div className={styles.matrixHeader}>
                  <div className={styles.matrixTitleGroup}>
                    <div className={styles.matrixTitle}>
                      Cached Verification Databases Matrix
                    </div>
                    <div className={styles.matrixSubtitle}>
                      Per-platform coverage across DAT / SMDB sources and exact
                      cryptographic checksum algorithms used during ROM
                      verification. Click any platform row to inspect cached
                      files and ROM checksum values.
                    </div>
                  </div>
                </div>

                {verificationMatrix ? (
                  <>
                    <div className={styles.kpiStrip}>
                      <div className={styles.kpiCard}>
                        <span className={styles.kpiLabel}>Cached Platforms</span>
                        <span className={styles.kpiValue}>
                          {verificationMatrix.cachedPlatformCount}
                        </span>
                        <span className={styles.kpiMeta}>
                          {verificationMatrix.rows.filter((r) => r.inLibrary).length}{' '}
                          in library
                        </span>
                      </div>

                      <div className={styles.kpiCard}>
                        <span className={styles.kpiLabel}>
                          Cached DAT / SMDB Files
                        </span>
                        <span className={styles.kpiValue}>
                          {verificationMatrix.totalDatabases}
                        </span>
                        <span className={styles.kpiMeta}>
                          No-Intro · Redump · SMDB · TOSEC
                        </span>
                      </div>

                      <div className={styles.kpiCard}>
                        <span className={styles.kpiLabel}>
                          Verified ROM Signatures
                        </span>
                        <span className={styles.kpiValue}>
                          {verificationMatrix.totalVerifiedEntries.toLocaleString()}
                        </span>
                        <span className={styles.kpiMeta}>
                          Deduplicated per platform
                        </span>
                      </div>

                      <div className={styles.kpiCard}>
                        <span className={styles.kpiLabel}>
                          Active Checksums
                        </span>
                        <span className={styles.kpiValue}>
                          {
                            [
                              verificationMatrix.totalCrc32,
                              verificationMatrix.totalMd5,
                              verificationMatrix.totalSha1,
                              verificationMatrix.totalSha256,
                              verificationMatrix.totalChdSha1,
                            ].filter((c) => c > 0).length
                          }
                          /5
                        </span>
                        <span className={styles.kpiMeta}>
                          {activeChecksumSummary}
                        </span>
                      </div>
                    </div>

                    <div className={styles.toolbar}>
                      <input
                        type="search"
                        className={styles.searchInput}
                        value={matrixFilter}
                        placeholder="Filter by platform, database name, or source..."
                        onChange={handleMatrixFilterChange}
                      />

                      <div className={styles.filterControls}>
                        {hasLibraryPlatforms ? (
                          <label className={styles.toggleLabel}>
                            <input
                              type="checkbox"
                              checked={libraryOnlyFilter}
                              onChange={handleLibraryOnlyToggle}
                            />
                            Library Platforms Only
                          </label>
                        ) : null}

                        <span className={styles.countSummary}>
                          Showing {filteredMatrixRows.length} of{' '}
                          {verificationMatrix.rows.length} platform(s)
                        </span>
                      </div>
                    </div>

                    {filteredMatrixRows.length > 0 ? (
                      <div className={styles.tableContainer}>
                        <table className={styles.matrixTable}>
                          <thead>
                            <tr className={styles.groupHeaderRow}>
                              <th colSpan={1}>Platform</th>
                              <th colSpan={5} className={styles.groupDivider}>
                                Databases Used
                              </th>
                              <th colSpan={5} className={styles.groupDivider}>
                                Verification Checksums (Verified Hash Count &amp;
                                Coverage)
                              </th>
                            </tr>
                            <tr className={styles.columnHeaderRow}>
                              <th>Platform / ROM Entries</th>
                              <th className={styles.groupDivider}>No-Intro</th>
                              <th>Redump</th>
                              <th>SMDB</th>
                              <th>TOSEC</th>
                              <th>Other</th>
                              <th className={styles.groupDivider}>CRC32</th>
                              <th>MD5</th>
                              <th>SHA-1</th>
                              <th>SHA-256</th>
                              <th>CHD-SHA1</th>
                            </tr>
                          </thead>
                          <tbody>
                            {filteredMatrixRows.map((row) => {
                              const isExpanded =
                                expandedPlatformKey === row.platformKey;

                              const renderHashCell = (
                                count: number,
                                isFirstInGroup = false,
                                isChd = false
                              ) => {
                                const pct =
                                  row.totalEntries > 0 && count > 0
                                    ? Math.min(
                                        100,
                                        Math.round(
                                          (count / row.totalEntries) * 100
                                        )
                                      )
                                    : 0;

                                return (
                                  <td
                                    className={`${styles.hashCell} ${
                                      isFirstInGroup ? styles.groupDivider : ''
                                    }`}
                                  >
                                    <span
                                      className={
                                        count > 0
                                          ? styles.hashCount
                                          : styles.hashCountZero
                                      }
                                    >
                                      {count > 0 ? count.toLocaleString() : '—'}
                                    </span>
                                    {count > 0 ? (
                                      <div
                                        className={styles.coverageTrack}
                                        title={`${pct}% of cached entries (${count.toLocaleString()} / ${row.totalEntries.toLocaleString()})`}
                                      >
                                        <div
                                          className={
                                            isChd
                                              ? styles.coverageFillAccent
                                              : styles.coverageFill
                                          }
                                          style={{ width: `${pct}%` }}
                                        />
                                      </div>
                                    ) : null}
                                  </td>
                                );
                              };

                              return (
                                <React.Fragment key={row.platformKey}>
                                  <tr
                                    className={`${styles.matrixRow} ${
                                      isExpanded ? styles.matrixRowExpanded : ''
                                    }`}
                                    onClick={() =>
                                      handleTogglePlatformRow(row.platformKey)
                                    }
                                  >
                                    <td className={styles.platformCell}>
                                      <div className={styles.platformRowTop}>
                                        <span className={styles.chevron}>
                                          {isExpanded ? '▼' : '▶'}
                                        </span>
                                        <span className={styles.platformName}>
                                          {row.platformName}
                                        </span>
                                        {row.inLibrary ? (
                                          <Label
                                            kind={kinds.INFO}
                                            size={sizes.SMALL}
                                          >
                                            Library
                                          </Label>
                                        ) : null}
                                      </div>
                                      <div className={styles.platformMeta}>
                                        {row.totalEntries.toLocaleString()}{' '}
                                        ROMs · {row.databases.length}{' '}
                                        {row.databases.length === 1
                                          ? 'database'
                                          : 'databases'}
                                      </div>
                                    </td>

                                    <td
                                      className={`${styles.sourceCell} ${styles.groupDivider}`}
                                    >
                                      {row.hasNoIntro ? (
                                        <span
                                          className={styles.checkActive}
                                          title="No-Intro DAT active"
                                        >
                                          ✓
                                        </span>
                                      ) : (
                                        <span className={styles.checkEmpty}>
                                          —
                                        </span>
                                      )}
                                    </td>
                                    <td className={styles.sourceCell}>
                                      {row.hasRedump ? (
                                        <span
                                          className={styles.checkActive}
                                          title="Redump DAT active"
                                        >
                                          ✓
                                        </span>
                                      ) : (
                                        <span className={styles.checkEmpty}>
                                          —
                                        </span>
                                      )}
                                    </td>
                                    <td className={styles.sourceCell}>
                                      {row.hasSmdb ? (
                                        <span
                                          className={styles.checkActive}
                                          title="SmokeMonster HTGDB / SMDB active"
                                        >
                                          ✓
                                        </span>
                                      ) : (
                                        <span className={styles.checkEmpty}>
                                          —
                                        </span>
                                      )}
                                    </td>
                                    <td className={styles.sourceCell}>
                                      {row.hasTosec ? (
                                        <span
                                          className={styles.checkActive}
                                          title="TOSEC DAT active"
                                        >
                                          ✓
                                        </span>
                                      ) : (
                                        <span className={styles.checkEmpty}>
                                          —
                                        </span>
                                      )}
                                    </td>
                                    <td className={styles.sourceCell}>
                                      {row.supplementalSources.length > 0 ? (
                                        <div className={styles.supplementalList}>
                                          {row.supplementalSources.map((src) => (
                                            <span
                                              key={src}
                                              className={styles.supplementalTag}
                                            >
                                              {src}
                                            </span>
                                          ))}
                                        </div>
                                      ) : (
                                        <span className={styles.checkEmpty}>
                                          —
                                        </span>
                                      )}
                                    </td>

                                    {renderHashCell(row.crc32Count, true)}
                                    {renderHashCell(row.md5Count)}
                                    {renderHashCell(row.sha1Count)}
                                    {renderHashCell(row.sha256Count)}
                                    {renderHashCell(row.chdSha1Count, false, true)}
                                  </tr>

                                  {isExpanded ? (
                                    <tr className={styles.drawerRow}>
                                      <td colSpan={11}>
                                        <div className={styles.drawerContent}>
                                          <div>
                                            <div
                                              className={
                                                styles.drawerSectionTitle
                                              }
                                            >
                                              Databases Used for{' '}
                                              {row.platformName}
                                            </div>
                                            {row.databases.length > 0 ? (
                                              <div className={styles.dbList}>
                                                {row.databases.map((db) => (
                                                  <div
                                                    key={db.id}
                                                    className={styles.dbCard}
                                                  >
                                                    <span
                                                      className={
                                                        styles.dbCardName
                                                      }
                                                    >
                                                      {db.name}
                                                    </span>
                                                    <span
                                                      className={
                                                        styles.dbCardMeta
                                                      }
                                                    >
                                                      {db.sourceType}
                                                      {db.version
                                                        ? ` · v${db.version}`
                                                        : ''}{' '}
                                                      ·{' '}
                                                      {db.entryCount.toLocaleString()}{' '}
                                                      entries
                                                    </span>
                                                  </div>
                                                ))}
                                              </div>
                                            ) : (
                                              <div
                                                className={styles.matrixSubtitle}
                                              >
                                                No cached DAT or SMDB files for
                                                this platform yet. Click Sync
                                                Online DAT &amp; SMDB Catalogs
                                                or upload a DAT/SMDB file above.
                                              </div>
                                            )}
                                          </div>

                                          {row.databases.length > 0 ? (
                                            <div>
                                              <div
                                                className={styles.entriesToolbar}
                                              >
                                                <div
                                                  className={
                                                    styles.drawerSectionTitle
                                                  }
                                                >
                                                  ROM Verification Checksum
                                                  Values
                                                </div>
                                                <input
                                                  type="search"
                                                  className={
                                                    styles.entriesSearchInput
                                                  }
                                                  value={entryQuery}
                                                  placeholder="Search ROM title or hex hash (CRC32, MD5, SHA-1, SHA-256, CHD)..."
                                                  onChange={handleEntryQueryChange}
                                                />
                                              </div>

                                              {isLoadingEntries ? (
                                                <LoadingIndicator />
                                              ) : inspectedEntries &&
                                                inspectedEntries.length > 0 ? (
                                                <div
                                                  className={
                                                    styles.entriesTableWrap
                                                  }
                                                >
                                                  <table
                                                    className={styles.entriesTable}
                                                  >
                                                    <thead>
                                                      <tr>
                                                        <th>
                                                          Game / Expected ROM
                                                        </th>
                                                        <th>Source Database</th>
                                                        <th>
                                                          Verification Checksums
                                                        </th>
                                                      </tr>
                                                    </thead>
                                                    <tbody>
                                                      {inspectedEntries.map(
                                                        (entry) => (
                                                          <tr key={entry.id}>
                                                            <td>
                                                              <div
                                                                className={
                                                                  styles.entryRomName
                                                                }
                                                              >
                                                                {entry.romName ||
                                                                  entry.gameName}
                                                              </div>
                                                              <div
                                                                className={
                                                                  styles.entryMeta
                                                                }
                                                              >
                                                                {entry.gameName}
                                                                {entry.region
                                                                  ? ` · ${entry.region}`
                                                                  : ''}
                                                              </div>
                                                            </td>
                                                            <td>
                                                              <div
                                                                className={
                                                                  styles.entryMeta
                                                                }
                                                              >
                                                                {
                                                                  entry.sourceDatabase
                                                                }
                                                              </div>
                                                            </td>
                                                            <td>
                                                              <div
                                                                className={
                                                                  styles.hashValueList
                                                                }
                                                              >
                                                                {entry.crc32 ? (
                                                                  <div
                                                                    className={
                                                                      styles.hashValueRow
                                                                    }
                                                                  >
                                                                    <span
                                                                      className={
                                                                        styles.hashAlgTag
                                                                      }
                                                                    >
                                                                      CRC32
                                                                    </span>
                                                                    <span>
                                                                      {
                                                                        entry.crc32
                                                                      }
                                                                    </span>
                                                                  </div>
                                                                ) : null}
                                                                {entry.md5 ? (
                                                                  <div
                                                                    className={
                                                                      styles.hashValueRow
                                                                    }
                                                                  >
                                                                    <span
                                                                      className={
                                                                        styles.hashAlgTag
                                                                      }
                                                                    >
                                                                      MD5
                                                                    </span>
                                                                    <span>
                                                                      {entry.md5}
                                                                    </span>
                                                                  </div>
                                                                ) : null}
                                                                {entry.sha1 ? (
                                                                  <div
                                                                    className={
                                                                      styles.hashValueRow
                                                                    }
                                                                  >
                                                                    <span
                                                                      className={
                                                                        styles.hashAlgTag
                                                                      }
                                                                    >
                                                                      SHA-1
                                                                    </span>
                                                                    <span>
                                                                      {entry.sha1}
                                                                    </span>
                                                                  </div>
                                                                ) : null}
                                                                {entry.sha256 ? (
                                                                  <div
                                                                    className={
                                                                      styles.hashValueRow
                                                                    }
                                                                  >
                                                                    <span
                                                                      className={
                                                                        styles.hashAlgTag
                                                                      }
                                                                    >
                                                                      SHA-256
                                                                    </span>
                                                                    <span>
                                                                      {
                                                                        entry.sha256
                                                                      }
                                                                    </span>
                                                                  </div>
                                                                ) : null}
                                                                {entry.chdSha1 ? (
                                                                  <div
                                                                    className={
                                                                      styles.hashValueRow
                                                                    }
                                                                  >
                                                                    <span
                                                                      className={
                                                                        styles.hashAlgTag
                                                                      }
                                                                    >
                                                                      CHD-SHA1
                                                                    </span>
                                                                    <span>
                                                                      {
                                                                        entry.chdSha1
                                                                      }
                                                                    </span>
                                                                  </div>
                                                                ) : null}
                                                              </div>
                                                            </td>
                                                          </tr>
                                                        )
                                                      )}
                                                    </tbody>
                                                  </table>
                                                </div>
                                              ) : (
                                                <div
                                                  className={
                                                    styles.matrixSubtitle
                                                  }
                                                >
                                                  No ROM checksum entries match
                                                  your search filter.
                                                </div>
                                              )}
                                            </div>
                                          ) : null}
                                        </div>
                                      </td>
                                    </tr>
                                  ) : null}
                                </React.Fragment>
                              );
                            })}
                          </tbody>
                        </table>
                      </div>
                    ) : (
                      <Alert kind={kinds.INFO}>
                        No verification databases match your current filter.
                        Sync online catalogs or import a DAT/SMDB file above.
                      </Alert>
                    )}
                  </>
                ) : isLoadingMatrix ? (
                  <LoadingIndicator />
                ) : null}
              </div>
            </FieldSet>
          </Form>

          <Modal
            isOpen={Boolean(editingScraper)}
            size={sizes.MEDIUM}
            onModalClose={handleCloseScraperModal}
          >
            {editingScraper ? (
              <ModalContent onModalClose={handleCloseScraperModal}>
                <ModalHeader>
                  Edit Metadata Scraper - {editingScraper.name}
                </ModalHeader>

                <ModalBody>
                  <Form>
                    <Alert kind={kinds.INFO}>
                      {editingScraper.description}
                    </Alert>

                    {scraperTestResult ? (
                      <Alert
                        kind={
                          scraperTestResult.success
                            ? kinds.SUCCESS
                            : kinds.DANGER
                        }
                      >
                        {scraperTestResult.message}
                        {scraperTestResult.quotaSummary
                          ? ` (${scraperTestResult.quotaSummary})`
                          : ''}
                      </Alert>
                    ) : null}

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Enable</FormLabel>
                      <FormInputHelpText text="Enable this metadata and artwork scraper" />
                      <CheckInput
                        name={`${editingScraper.id}_enabled`}
                        value={editingScraper.enabled}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Priority (1 = Highest)</FormLabel>
                      <FormInputHelpText text="Lower numbers run first; Controllarr cascades to the next scraper for any missing assets" />
                      <FormInput
                        type={inputTypes.NUMBER}
                        name={`${editingScraper.id}_priority`}
                        value={editingScraper.priority}
                        min={1}
                        max={10}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    {editingScraper.id === 'screenscraper' ? (
                      <>
                        <FormRow size={sizes.MEDIUM}>
                          <FormLabel>ScreenScraper Username</FormLabel>
                          <FormInputHelpText text="Your registered ScreenScraper.fr member username" />
                          <FormInput
                            type={inputTypes.TEXT}
                            name={`${editingScraper.id}_username`}
                            value={editingScraper.username}
                            placeholder="ScreenScraper username"
                            onChange={handleScraperFieldChange}
                          />
                        </FormRow>

                        <FormRow size={sizes.MEDIUM}>
                          <FormLabel>ScreenScraper Password</FormLabel>
                          <FormInputHelpText text="Your ScreenScraper.fr account password" />
                          <FormInput
                            type={inputTypes.PASSWORD}
                            name={`${editingScraper.id}_password`}
                            value={editingScraper.password}
                            placeholder="ScreenScraper password"
                            onChange={handleScraperFieldChange}
                          />
                        </FormRow>
                      </>
                    ) : null}

                    {editingScraper.id === 'igdb' ? (
                      <>
                        <FormRow size={sizes.MEDIUM}>
                          <FormLabel>Twitch / IGDB Client ID</FormLabel>
                          <FormInputHelpText text="Client ID from the Twitch Developer Console (dev.twitch.tv)" />
                          <FormInput
                            type={inputTypes.TEXT}
                            name={`${editingScraper.id}_clientId`}
                            value={editingScraper.clientId}
                            placeholder="Twitch Client ID"
                            onChange={handleScraperFieldChange}
                          />
                        </FormRow>

                        <FormRow size={sizes.MEDIUM}>
                          <FormLabel>Twitch / IGDB Client Secret</FormLabel>
                          <FormInputHelpText text="Client Secret from the Twitch Developer Console" />
                          <FormInput
                            type={inputTypes.PASSWORD}
                            name={`${editingScraper.id}_clientSecret`}
                            value={editingScraper.clientSecret}
                            placeholder="Twitch Client Secret"
                            onChange={handleScraperFieldChange}
                          />
                        </FormRow>
                      </>
                    ) : null}

                    {editingScraper.id === 'thegamesdb' ? (
                      <FormRow size={sizes.MEDIUM}>
                        <FormLabel>TheGamesDB API Key</FormLabel>
                        <FormInputHelpText text="Public or private API key from thegamesdb.net" />
                        <FormInput
                          type={inputTypes.PASSWORD}
                          name={`${editingScraper.id}_apiKey`}
                          value={editingScraper.apiKey}
                          placeholder="TheGamesDB API Key"
                          onChange={handleScraperFieldChange}
                        />
                      </FormRow>
                    ) : null}

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Publishing &amp; Release Metadata</FormLabel>
                      <FormInputHelpText text="Synopsis, release date, developer, publisher, and genres" />
                      <CheckInput
                        name={`${editingScraper.id}_publishingMetadata`}
                        value={editingScraper.publishingMetadata}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>2D Box Art (media/box2d)</FormLabel>
                      <FormInputHelpText text="Regional 2D front box art" />
                      <CheckInput
                        name={`${editingScraper.id}_boxArt2d`}
                        value={editingScraper.boxArt2d}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>3D Box Art Renders (media/box3d)</FormLabel>
                      <FormInputHelpText text="Angled 3D box art renders" />
                      <CheckInput
                        name={`${editingScraper.id}_boxArt3d`}
                        value={editingScraper.boxArt3d}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>
                        Gameplay Screenshots (media/screenshots)
                      </FormLabel>
                      <FormInputHelpText text="In-game gameplay screenshots" />
                      <CheckInput
                        name={`${editingScraper.id}_screenshots`}
                        value={editingScraper.screenshots}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>Title Screens (media/titlescreens)</FormLabel>
                      <FormInputHelpText text="Title screen captures" />
                      <CheckInput
                        name={`${editingScraper.id}_titleScreens`}
                        value={editingScraper.titleScreens}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>
                        Clear Logos / Wheel Art (media/marquee)
                      </FormLabel>
                      <FormInputHelpText text="Transparent clear logos / marquee art" />
                      <CheckInput
                        name={`${editingScraper.id}_clearLogos`}
                        value={editingScraper.clearLogos}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>
                        Gameplay Video Previews (media/videos/*.mp4)
                      </FormLabel>
                      <FormInputHelpText text="Short gameplay video snaps (.mp4)" />
                      <CheckInput
                        name={`${editingScraper.id}_videoPreviews`}
                        value={editingScraper.videoPreviews}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>

                    <FormRow size={sizes.MEDIUM}>
                      <FormLabel>
                        Instruction Manuals (media/manuals/*.pdf)
                      </FormLabel>
                      <FormInputHelpText text="Scanned instruction manuals (.pdf)" />
                      <CheckInput
                        name={`${editingScraper.id}_manualsPdf`}
                        value={editingScraper.manualsPdf}
                        onChange={handleScraperFieldChange}
                      />
                    </FormRow>
                  </Form>
                </ModalBody>

                <ModalFooter>
                  <Button
                    isDisabled={isTestingScraper}
                    onPress={() => {
                      setScraperTestResult(null);
                      testScraperConnection(editingScraper);
                    }}
                  >
                    {isTestingScraper ? 'Testing...' : 'Test Connection'}
                  </Button>
                  <Button onPress={handleCloseScraperModal}>
                    {translate('Cancel')}
                  </Button>
                  <Button kind={kinds.PRIMARY} onPress={handleModalSavePress}>
                    {translate('Save')}
                  </Button>
                </ModalFooter>
              </ModalContent>
            ) : null}
          </Modal>
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default MetadataSettings;
