import React, { useCallback, useEffect, useState } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import SelectInput, { SelectInputOption } from 'Components/Form/SelectInput';
import Label from 'Components/Label';
import SpinnerButton from 'Components/Link/SpinnerButton';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { inputTypes, kinds, sizes } from 'Helpers/Props';
import settingsStyles from 'Settings/Settings.module.css';
import SettingsPage from 'Settings/SettingsPage';
import { InputChanged } from 'typings/inputs';
import fetchJson from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import getQueryString from 'Utilities/Fetch/getQueryString';
import translate from 'Utilities/String/translate';
import styles from './LibretroSettings.module.css';

export type SaveLocationMode = 'alongside' | 'centralized';

export interface LibretroLauncherConfig {
  enableWebPlayer: boolean;
  preferredLaunchMode: string;
  retroArchExecutablePath: string;
  libretroCoresDirectory: string;
  retroArchConfigPath: string;
  emulatorJsDataPath: string;
  defaultShader: string;
  autoInjectBios: boolean;
  persistBatterySaves: boolean;
  saveLocationMode: SaveLocationMode;
  savesDirectory: string;
  enableRetroAchievementsInPlayer: boolean;
  fullScreenOnLaunch: boolean;
  coreOverrides: Record<string, string>;
}

export interface LibretroPlatformCoreOption {
  platformKey: string;
  platformName: string;
  defaultCore: string;
  selectedCore: string;
  availableCores: string[];
  supportsWebAssembly: boolean;
  emulatorJsCoreName: string;
}

export const LIBRETRO_STORAGE_KEY = 'controllarr_libretro_config_v1';

const DEFAULT_CONFIG: LibretroLauncherConfig = {
  enableWebPlayer: true,
  preferredLaunchMode: 'web',
  retroArchExecutablePath: '',
  libretroCoresDirectory: '',
  retroArchConfigPath: '',
  emulatorJsDataPath: 'https://cdn.emulatorjs.org/stable/data/',
  defaultShader: 'none',
  autoInjectBios: true,
  persistBatterySaves: true,
  saveLocationMode: 'alongside',
  savesDirectory: '',
  enableRetroAchievementsInPlayer: true,
  fullScreenOnLaunch: false,
  coreOverrides: {},
};

const FALLBACK_PLATFORMS: LibretroPlatformCoreOption[] = [
  {
    platformKey: 'NES',
    platformName: 'Nintendo Entertainment System / Famicom',
    defaultCore: 'nestopia',
    selectedCore: 'nestopia',
    availableCores: ['nestopia', 'fceumm', 'mesen', 'quicknes'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'nes',
  },
  {
    platformKey: 'SNES',
    platformName: 'Super Nintendo / Super Famicom',
    defaultCore: 'snes9x',
    selectedCore: 'snes9x',
    availableCores: ['snes9x', 'snes9x2010', 'bsnes', 'mesen-s'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'snes',
  },
  {
    platformKey: 'Game Boy',
    platformName: 'Nintendo Game Boy',
    defaultCore: 'sameboy',
    selectedCore: 'sameboy',
    availableCores: ['sameboy', 'gambatte', 'mgba', 'gearboy'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'gb',
  },
  {
    platformKey: 'Game Boy Color',
    platformName: 'Nintendo Game Boy Color',
    defaultCore: 'sameboy',
    selectedCore: 'sameboy',
    availableCores: ['sameboy', 'gambatte', 'mgba', 'gearboy'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'gb',
  },
  {
    platformKey: 'Game Boy Advance',
    platformName: 'Nintendo Game Boy Advance',
    defaultCore: 'mgba',
    selectedCore: 'mgba',
    availableCores: ['mgba', 'vba_next', 'gpsp', 'beetle_gba'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'gba',
  },
  {
    platformKey: 'Nintendo 64DD',
    platformName: 'Nintendo 64DD',
    defaultCore: 'parallel_n64',
    selectedCore: 'parallel_n64',
    availableCores: ['parallel_n64', 'mupen64plus_next'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'parallel_n64',
  },
  {
    platformKey: 'Nintendo 64',
    platformName: 'Nintendo 64',
    defaultCore: 'mupen64plus_next',
    selectedCore: 'mupen64plus_next',
    availableCores: ['mupen64plus_next', 'parallel_n64'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'n64',
  },
  {
    platformKey: 'Nintendo DSiWare',
    platformName: 'Nintendo DSi Shop / DSiWare',
    defaultCore: 'melonds',
    selectedCore: 'melonds',
    availableCores: ['melonds', 'desmume'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'nds',
  },
  {
    platformKey: 'Nintendo DS',
    platformName: 'Nintendo DS',
    defaultCore: 'melonds',
    selectedCore: 'melonds',
    availableCores: ['melonds', 'desmume', 'desmume2015'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'nds',
  },
  {
    platformKey: 'Genesis',
    platformName: 'Sega Genesis / Mega Drive',
    defaultCore: 'genesis_plus_gx',
    selectedCore: 'genesis_plus_gx',
    availableCores: ['genesis_plus_gx', 'picodrive', 'blastem'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'segaMD',
  },
  {
    platformKey: 'Master System',
    platformName: 'Sega Master System / Game Gear',
    defaultCore: 'genesis_plus_gx',
    selectedCore: 'genesis_plus_gx',
    availableCores: ['genesis_plus_gx', 'picodrive', 'gearsystem'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'segaMS',
  },
  {
    platformKey: 'Sega CD',
    platformName: 'Sega CD / Mega-CD & 32X',
    defaultCore: 'genesis_plus_gx',
    selectedCore: 'genesis_plus_gx',
    availableCores: ['genesis_plus_gx', 'picodrive'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'segaCD',
  },
  {
    platformKey: 'Sega Saturn',
    platformName: 'Sega Saturn',
    defaultCore: 'yabause',
    selectedCore: 'yabause',
    availableCores: ['yabause', 'beetle_saturn', 'kronos'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'segaSaturn',
  },
  {
    platformKey: 'PlayStation',
    platformName: 'Sony PlayStation (PS1)',
    defaultCore: 'mednafen_psx_hw',
    selectedCore: 'mednafen_psx_hw',
    availableCores: [
      'mednafen_psx_hw',
      'pcsx_rearmed',
      'swanstation',
      'mednafen_psx',
    ],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'psx',
  },
  {
    platformKey: 'PSP',
    platformName: 'Sony PlayStation Portable (PSP)',
    defaultCore: 'ppsspp',
    selectedCore: 'ppsspp',
    availableCores: ['ppsspp'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'psp',
  },
  {
    platformKey: 'TurboGrafx-16',
    platformName: 'NEC TurboGrafx-16 / PC Engine',
    defaultCore: 'mednafen_pce_fast',
    selectedCore: 'mednafen_pce_fast',
    availableCores: ['mednafen_pce_fast', 'mednafen_supergrafx'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'pce',
  },
  {
    platformKey: '3DO',
    platformName: '3DO Interactive Multiplayer',
    defaultCore: 'opera',
    selectedCore: 'opera',
    availableCores: ['opera'],
    supportsWebAssembly: true,
    emulatorJsCoreName: '3do',
  },
  {
    platformKey: 'PC-FX',
    platformName: 'NEC PC-FX',
    defaultCore: 'mednafen_pcfx',
    selectedCore: 'mednafen_pcfx',
    availableCores: ['mednafen_pcfx'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'pcfx',
  },
  {
    platformKey: 'CD-i',
    platformName: 'Philips CD-i',
    defaultCore: 'same_cdi',
    selectedCore: 'same_cdi',
    availableCores: ['same_cdi'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'same_cdi',
  },
  {
    platformKey: 'Amiga CD32',
    platformName: 'Commodore Amiga CD32',
    defaultCore: 'puae',
    selectedCore: 'puae',
    availableCores: ['puae'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'amiga',
  },
  {
    platformKey: 'Amstrad GX4000',
    platformName: 'Amstrad GX4000',
    defaultCore: 'cap32',
    selectedCore: 'cap32',
    availableCores: ['cap32', 'crocods'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'cap32',
  },
  {
    platformKey: 'Intellivision',
    platformName: 'Mattel Intellivision',
    defaultCore: 'freeintv',
    selectedCore: 'freeintv',
    availableCores: ['freeintv'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'intv',
  },
  {
    platformKey: 'Neo Geo CD',
    platformName: 'SNK Neo Geo CD',
    defaultCore: 'neocd',
    selectedCore: 'neocd',
    availableCores: ['neocd', 'fbneo'],
    supportsWebAssembly: false,
    emulatorJsCoreName: 'neocd',
  },
  {
    platformKey: 'Neo Geo',
    platformName: 'SNK Neo Geo (AES / MVS)',
    defaultCore: 'fbneo',
    selectedCore: 'fbneo',
    availableCores: ['fbneo', 'mame2003_plus'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'arcade',
  },
  {
    platformKey: 'Atari 2600',
    platformName: 'Atari 2600 / 7800 / Lynx / Jaguar',
    defaultCore: 'stella',
    selectedCore: 'stella',
    availableCores: ['stella', 'prosystem', 'handy', 'virtualjaguar'],
    supportsWebAssembly: true,
    emulatorJsCoreName: 'atari2600',
  },
  {
    platformKey: 'Atari Jaguar CD',
    platformName: 'Atari Jaguar CD',
    defaultCore: 'virtualjaguar',
    selectedCore: 'virtualjaguar',
    availableCores: ['virtualjaguar'],
    supportsWebAssembly: false,
    emulatorJsCoreName: 'jaguarcd',
  },
  {
    platformKey: 'PlayStation 2',
    platformName: 'Sony PlayStation 2 (PS2)',
    defaultCore: 'pcsx2',
    selectedCore: 'pcsx2',
    availableCores: ['pcsx2', 'play'],
    supportsWebAssembly: false,
    emulatorJsCoreName: 'ps2',
  },
  {
    platformKey: 'PlayStation 3',
    platformName: 'Sony PlayStation 3 (PS3)',
    defaultCore: 'rpcs3',
    selectedCore: 'rpcs3',
    availableCores: ['rpcs3'],
    supportsWebAssembly: false,
    emulatorJsCoreName: 'ps3',
  },
  {
    platformKey: 'PlayStation Vita',
    platformName: 'Sony PlayStation Vita',
    defaultCore: 'vita3k',
    selectedCore: 'vita3k',
    availableCores: ['vita3k'],
    supportsWebAssembly: false,
    emulatorJsCoreName: 'psvita',
  },
  {
    platformKey: 'GameCube',
    platformName: 'Nintendo GameCube / Wii',
    defaultCore: 'dolphin',
    selectedCore: 'dolphin',
    availableCores: ['dolphin'],
    supportsWebAssembly: false,
    emulatorJsCoreName: 'dolphin',
  },
  {
    platformKey: 'Wii U',
    platformName: 'Nintendo Wii U',
    defaultCore: 'cemu',
    selectedCore: 'cemu',
    availableCores: ['cemu'],
    supportsWebAssembly: false,
    emulatorJsCoreName: 'wiiu',
  },
  {
    platformKey: 'Nintendo 3DS',
    platformName: 'Nintendo 3DS',
    defaultCore: 'azahar',
    selectedCore: 'azahar',
    availableCores: ['azahar', 'citra'],
    supportsWebAssembly: true,
    emulatorJsCoreName: '3ds',
  },
];

const launchModeOptions: SelectInputOption[] = [
  {
    key: 'web',
    value: 'In-Browser Libretro Web Player (WebAssembly / EmulatorJS)',
  },
  {
    key: 'retroarch',
    value: 'Local RetroArch Desktop Process',
  },
  {
    key: 'protocol',
    value: 'Desktop URI Protocol Handler (controllarr://play)',
  },
];

const shaderOptions: SelectInputOption[] = [
  { key: 'none', value: 'None (Crisp Raw Pixels)' },
  { key: 'crt-mattias', value: 'CRT-Mattias (Curved Trinitron Scanlines)' },
  { key: 'crt-easymode', value: 'CRT-EasyMode (Clean Aperture Grille)' },
  { key: 'crt-aperture', value: 'CRT-Aperture (Sharp PVM Phosphor)' },
  { key: 'crt-geom', value: 'CRT-Geom (Classic Arcade Monitor)' },
  { key: 'lcd-grid-v2', value: 'LCD-Grid v2 (Handheld Dot Matrix)' },
  { key: '2xScaleHQ', value: '2xScaleHQ (Smooth Pixel Upscaler)' },
  { key: 'sabr', value: 'SABR v3.0 (Vectorized Pixel Smoothing)' },
];

const saveLocationModeOptions: SelectInputOption[] = [
  {
    key: 'alongside',
    value: 'Alongside ROMs (Recommended for Syncthing & Flash-Carts)',
  },
  {
    key: 'centralized',
    value: 'Centralized Saves Directory',
  },
];

export function loadLocalLibretroConfig(): LibretroLauncherConfig {
  try {
    const raw = window.localStorage.getItem(LIBRETRO_STORAGE_KEY);

    if (raw) {
      return { ...DEFAULT_CONFIG, ...JSON.parse(raw) };
    }
  } catch {
    // ignore storage errors
  }

  return DEFAULT_CONFIG;
}

interface PlatformCoreCardProps {
  platform: LibretroPlatformCoreOption;
  activeCore: string;
  onCoreChange: (platformKey: string, coreValue: string) => void;
  onResetCore: (platformKey: string) => void;
}

function PlatformCoreCard({
  platform,
  activeCore,
  onCoreChange,
  onResetCore,
}: PlatformCoreCardProps) {
  const handleSelectChange = useCallback(
    ({ value }: InputChanged<string>) => {
      onCoreChange(platform.platformKey, String(value));
    },
    [onCoreChange, platform.platformKey]
  );

  const handleResetClick = useCallback(() => {
    onResetCore(platform.platformKey);
  }, [onResetCore, platform.platformKey]);

  const coreSelectOptions: SelectInputOption[] = platform.availableCores.map(
    (coreName) => ({
      key: coreName,
      value:
        coreName === platform.defaultCore ? `${coreName} (Default)` : coreName,
    })
  );

  const isDefaultCore = activeCore === platform.defaultCore;

  return (
    <div className={styles.coreCard}>
      <div className={styles.coreCardHeader}>
        <span className={styles.platformName}>{platform.platformName}</span>
        <Label
          kind={platform.supportsWebAssembly ? kinds.SUCCESS : kinds.INFO}
          size={sizes.SMALL}
        >
          {platform.supportsWebAssembly ? 'WASM + Desktop' : 'Desktop Only'}
        </Label>
      </div>

      <div className={styles.coreCardControls}>
        <div className={styles.coreSelectWrapper}>
          <SelectInput
            name={`core_${platform.platformKey}`}
            value={activeCore}
            values={coreSelectOptions}
            onChange={handleSelectChange}
          />
        </div>

        {isDefaultCore ? null : (
          <button
            type="button"
            className={styles.resetButton}
            title={`Reset to ${platform.defaultCore}`}
            onClick={handleResetClick}
          >
            Reset
          </button>
        )}
      </div>
    </div>
  );
}

export type DesktopPathKey =
  | 'retroArchExecutablePath'
  | 'libretroCoresDirectory'
  | 'retroArchConfigPath'
  | 'savesDirectory';

export type PathVerificationStatus = 'found' | 'notFound' | 'notConfigured';

interface FileSystemEntry {
  path: string;
  name: string;
  type: string;
}

interface FileSystemLookupResponse {
  parent: string | null;
  directories: FileSystemEntry[];
  files: FileSystemEntry[];
}

function normalizePathForCompare(value: string): string {
  return value
    .trim()
    .replace(/[\\/]+$/, '')
    .replace(/\\/g, '/')
    .toLowerCase();
}

async function verifyServerPath(
  rawPath: string,
  expectedType: 'file' | 'folder'
): Promise<PathVerificationStatus> {
  const trimmed = rawPath.trim();

  if (!trimmed) {
    return 'notConfigured';
  }

  const isRootPath = trimmed === '/' || /^[a-zA-Z]:[\\/]?$/.test(trimmed);
  const queryPath = isRootPath ? trimmed : trimmed.replace(/[\\/]+$/, '');

  try {
    const response = await fetchJson<FileSystemLookupResponse, unknown>({
      path:
        getQueryPath('/filesystem') +
        getQueryString({
          path: queryPath,
          includeFiles: true,
          allowFoldersWithoutTrailingSlashes: isRootPath,
        }),
      headers: {
        'X-Api-Key': window.Controllarr.apiKey,
        'X-Controllarr-Client': 'Controllarr',
      },
    });

    if (isRootPath) {
      if (expectedType !== 'folder') {
        return 'notFound';
      }

      const hasEntries =
        (response.directories?.length ?? 0) > 0 ||
        (response.files?.length ?? 0) > 0;

      return hasEntries ? 'found' : 'notFound';
    }

    const normalizedTarget = normalizePathForCompare(queryPath);
    const entries =
      expectedType === 'file'
        ? response.files ?? []
        : response.directories ?? [];

    const exists = entries.some(
      (entry) => normalizePathForCompare(entry.path) === normalizedTarget
    );

    return exists ? 'found' : 'notFound';
  } catch {
    return 'notFound';
  }
}

function renderPathStatusBadge(status?: PathVerificationStatus) {
  if (!status) {
    return null;
  }

  if (status === 'found') {
    return (
      <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
        {translate('Found')}
      </Label>
    );
  }

  if (status === 'notFound') {
    return (
      <Label kind={kinds.DANGER} size={sizes.SMALL}>
        {translate('NotFound')}
      </Label>
    );
  }

  return (
    <Label kind={kinds.DEFAULT} size={sizes.SMALL}>
      {translate('NotConfigured')}
    </Label>
  );
}

function LibretroSettings() {
  const [config, setConfig] = useState<LibretroLauncherConfig>(
    loadLocalLibretroConfig
  );
  const [hasPendingChanges, setHasPendingChanges] = useState(false);
  const [savedNotice, setSavedNotice] = useState(false);
  const [isVerifyingPaths, setIsVerifyingPaths] = useState(false);
  const [pathStatuses, setPathStatuses] = useState<
    Partial<Record<DesktopPathKey, PathVerificationStatus>>
  >({});

  const { data: remoteConfig } = useApiQuery<LibretroLauncherConfig>({
    path: '/gamelauncher/config',
  });

  const { data: remoteCores } = useApiQuery<LibretroPlatformCoreOption[]>({
    path: '/gamelauncher/cores',
  });

  useEffect(() => {
    if (remoteConfig) {
      setConfig((prev) => ({
        ...prev,
        ...remoteConfig,
        coreOverrides: {
          ...prev.coreOverrides,
          ...(remoteConfig.coreOverrides ?? {}),
        },
      }));
    }
  }, [remoteConfig]);

  const { mutate: saveRemoteConfig } = useApiMutation<
    LibretroLauncherConfig,
    LibretroLauncherConfig
  >({
    path: '/gamelauncher/config',
    method: 'POST',
    mutationOptions: {
      onSuccess: (saved) => {
        window.localStorage.setItem(
          LIBRETRO_STORAGE_KEY,
          JSON.stringify(saved)
        );
        setHasPendingChanges(false);
        setSavedNotice(true);
      },
    },
  });

  const handleCheckChange = useCallback(
    ({ name, value }: InputChanged<boolean>) => {
      setConfig((prev) => ({
        ...prev,
        [name]: Boolean(value),
      }));
      setHasPendingChanges(true);
      setSavedNotice(false);
    },
    []
  );

  const handleTextChange = useCallback(
    ({ name, value }: InputChanged<string>) => {
      setConfig((prev) => ({
        ...prev,
        [name]: value ?? '',
      }));

      if (
        name === 'retroArchExecutablePath' ||
        name === 'libretroCoresDirectory' ||
        name === 'retroArchConfigPath' ||
        name === 'savesDirectory'
      ) {
        setPathStatuses((prev) => {
          if (!(name in prev)) {
            return prev;
          }

          const next = { ...prev };
          delete next[name];
          return next;
        });
      }

      setHasPendingChanges(true);
      setSavedNotice(false);
    },
    []
  );

  const handleVerifyPaths = useCallback(async () => {
    setIsVerifyingPaths(true);

    try {
      const [executableStatus, coresStatus, configStatus, savesStatus] =
        await Promise.all([
          verifyServerPath(config.retroArchExecutablePath, 'file'),
          verifyServerPath(config.libretroCoresDirectory, 'folder'),
          verifyServerPath(config.retroArchConfigPath, 'file'),
          config.saveLocationMode === 'centralized'
            ? verifyServerPath(config.savesDirectory, 'folder')
            : Promise.resolve(undefined),
        ]);

      setPathStatuses({
        retroArchExecutablePath: executableStatus,
        libretroCoresDirectory: coresStatus,
        retroArchConfigPath: configStatus,
        ...(savesStatus ? { savesDirectory: savesStatus } : {}),
      });
    } finally {
      setIsVerifyingPaths(false);
    }
  }, [
    config.libretroCoresDirectory,
    config.retroArchConfigPath,
    config.retroArchExecutablePath,
    config.saveLocationMode,
    config.savesDirectory,
  ]);

  const handleCoreOverrideChange = useCallback(
    (platformKey: string, coreValue: string) => {
      setConfig((prev) => ({
        ...prev,
        coreOverrides: {
          ...prev.coreOverrides,
          [platformKey]: coreValue,
        },
      }));
      setHasPendingChanges(true);
      setSavedNotice(false);
    },
    []
  );

  const handleResetCore = useCallback((platformKey: string) => {
    setConfig((prev) => {
      const nextOverrides = { ...prev.coreOverrides };
      delete nextOverrides[platformKey];

      return {
        ...prev,
        coreOverrides: nextOverrides,
      };
    });
    setHasPendingChanges(true);
    setSavedNotice(false);
  }, []);

  const handleSavePress = useCallback(() => {
    window.localStorage.setItem(LIBRETRO_STORAGE_KEY, JSON.stringify(config));
    saveRemoteConfig(config);
    setHasPendingChanges(false);
    setSavedNotice(true);
  }, [config, saveRemoteConfig]);

  const platformList =
    remoteCores && remoteCores.length > 0 ? remoteCores : FALLBACK_PLATFORMS;

  return (
    <SettingsPage
      title={translate('LibretroSettings')}
      showSave={true}
      hasPendingChanges={hasPendingChanges}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Settings')}
            title={translate('Libretro')}
          />

          {savedNotice ? (
            <Alert kind={kinds.SUCCESS}>
              Libretro emulation settings and per-platform core assignments
              saved.
            </Alert>
          ) : null}

          <Form>
            <FieldSet
              legend="Emulation & Game Launch Behavior"
              caption="Configure how Controllarr launches downloaded ROMs in the browser or via local Libretro / RetroArch installations"
            >
              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  Enable In-Browser Libretro Web Player{' '}
                  <Label kind={kinds.SUCCESS} size={sizes.SMALL}>
                    WebAssembly
                  </Label>
                </FormLabel>
                <FormInputHelpText text="Allow launching downloaded ROMs directly inside Controllarr using WebAssembly Libretro cores (EmulatorJS)" />
                <CheckInput
                  name="enableWebPlayer"
                  value={config.enableWebPlayer}
                  onChange={handleCheckChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Preferred Game Launch Mode</FormLabel>
                <FormInputHelpText text="Choose what happens when clicking Play on a game or platform in your library" />
                <SelectInput
                  name="preferredLaunchMode"
                  value={config.preferredLaunchMode}
                  values={launchModeOptions}
                  onChange={handleTextChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Default CRT / LCD Shader Filter</FormLabel>
                <FormInputHelpText text="Default WebGL shader applied when booting games in the Libretro Web Player" />
                <SelectInput
                  name="defaultShader"
                  value={config.defaultShader}
                  values={shaderOptions}
                  onChange={handleTextChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Auto-Inject Verified Platform BIOS</FormLabel>
                <FormInputHelpText text="Automatically mount verified BIOS firmware from the platform's /bios folder (PS1, Sega CD, Saturn, PC-FX, Amiga CD32, CD-i, GBA, FDS, Intellivision, NDS/DSi) when starting a Libretro core" />
                <CheckInput
                  name="autoInjectBios"
                  value={config.autoInjectBios}
                  onChange={handleCheckChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  Persist Battery Saves (.srm / .sav) &amp; Save States
                </FormLabel>
                <FormInputHelpText text="Automatically store and restore battery-backed SRAM saves and emulator states across play sessions" />
                <CheckInput
                  name="persistBatterySaves"
                  value={config.persistBatterySaves}
                  onChange={handleCheckChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Save &amp; State Location Mode</FormLabel>
                <FormInputHelpText text="Choose whether battery saves (.srm/.sav) and save states are stored alongside each ROM (ideal for Syncthing and flash-carts) or in a single centralized saves directory" />
                <SelectInput
                  name="saveLocationMode"
                  value={config.saveLocationMode || 'alongside'}
                  values={saveLocationModeOptions}
                  onChange={handleTextChange}
                />
              </FormRow>

              {config.saveLocationMode === 'centralized' ? (
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>
                    Saves &amp; States Directory{' '}
                    {renderPathStatusBadge(pathStatuses.savesDirectory)}
                  </FormLabel>
                  <FormInputHelpText text="Centralized directory where Libretro battery saves (.srm/.sav) and save states are stored" />
                  <FormInput
                    type={inputTypes.PATH}
                    includeFiles={false}
                    name="savesDirectory"
                    value={config.savesDirectory}
                    placeholder="e.g. D:\Emulation\Saves or /data/saves"
                    onChange={handleTextChange}
                  />
                </FormRow>
              ) : null}

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Pass RetroAchievements Session to Player</FormLabel>
                <FormInputHelpText text="Forward your configured RetroAchievements credentials when launching supported Libretro cores" />
                <CheckInput
                  name="enableRetroAchievementsInPlayer"
                  value={config.enableRetroAchievementsInPlayer}
                  onChange={handleCheckChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Start Emulator in Fullscreen</FormLabel>
                <FormInputHelpText text="Automatically enter fullscreen when launching a game in Web Player or Desktop RetroArch (-f)" />
                <CheckInput
                  name="fullScreenOnLaunch"
                  value={config.fullScreenOnLaunch}
                  onChange={handleCheckChange}
                />
              </FormRow>
            </FieldSet>

            <FieldSet
              legend="Desktop RetroArch Integration"
              caption="Optional local paths for launching games directly into a native Desktop RetroArch installation on the host machine"
            >
              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  RetroArch Executable Path{' '}
                  {renderPathStatusBadge(pathStatuses.retroArchExecutablePath)}
                </FormLabel>
                <FormInputHelpText text="Full path to retroarch.exe (Windows), RetroArch.app/Contents/MacOS/RetroArch (macOS), or /usr/bin/retroarch (Linux)" />
                <FormInput
                  type={inputTypes.PATH}
                  includeFiles={true}
                  name="retroArchExecutablePath"
                  value={config.retroArchExecutablePath}
                  placeholder="e.g. C:\RetroArch-Win64\retroarch.exe or /usr/bin/retroarch"
                  onChange={handleTextChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  Libretro Cores Directory{' '}
                  {renderPathStatusBadge(pathStatuses.libretroCoresDirectory)}
                </FormLabel>
                <FormInputHelpText text="Directory containing compiled *_libretro.dll / .dylib / .so core binaries" />
                <FormInput
                  type={inputTypes.PATH}
                  includeFiles={false}
                  name="libretroCoresDirectory"
                  value={config.libretroCoresDirectory}
                  placeholder="e.g. C:\RetroArch-Win64\cores or ~/.config/retroarch/cores"
                  onChange={handleTextChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  Custom RetroArch Config Path (Optional){' '}
                  {renderPathStatusBadge(pathStatuses.retroArchConfigPath)}
                </FormLabel>
                <FormInputHelpText text="Optional custom retroarch.cfg file passed via --config when launching desktop games" />
                <FormInput
                  type={inputTypes.PATH}
                  includeFiles={true}
                  name="retroArchConfigPath"
                  value={config.retroArchConfigPath}
                  placeholder="e.g. C:\RetroArch-Win64\retroarch.cfg"
                  onChange={handleTextChange}
                />
              </FormRow>

              <div className={styles.verifyPathsRow}>
                <SpinnerButton
                  kind={kinds.DEFAULT}
                  isSpinning={isVerifyingPaths}
                  onPress={handleVerifyPaths}
                >
                  {isVerifyingPaths
                    ? translate('VerifyingPaths')
                    : translate('VerifyPaths')}
                </SpinnerButton>
              </div>
            </FieldSet>

            <FieldSet
              legend="WebAssembly Core Asset Delivery"
              caption="Configure the CDN or self-hosted static directory serving compiled Libretro WebAssembly (.wasm) core bundles"
            >
              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Libretro WebAssembly Data URL</FormLabel>
                <FormInputHelpText text="Base URL providing loader.js and compiled WebAssembly Libretro cores (defaults to official EmulatorJS stable CDN)" />
                <FormInput
                  type={inputTypes.TEXT}
                  name="emulatorJsDataPath"
                  value={config.emulatorJsDataPath}
                  placeholder="https://cdn.emulatorjs.org/stable/data/"
                  onChange={handleTextChange}
                />
              </FormRow>
            </FieldSet>

            <FieldSet
              legend="Per-Platform Libretro Core Assignments"
              caption="Select your preferred Libretro emulator core for each console and handheld platform"
            >
              <div className={styles.coreGrid}>
                {platformList.map((platform) => {
                  const activeCore =
                    config.coreOverrides?.[platform.platformKey] ||
                    platform.selectedCore ||
                    platform.defaultCore;

                  return (
                    <PlatformCoreCard
                      key={platform.platformKey}
                      platform={platform}
                      activeCore={activeCore}
                      onCoreChange={handleCoreOverrideChange}
                      onResetCore={handleResetCore}
                    />
                  );
                })}
              </div>
            </FieldSet>
          </Form>
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default LibretroSettings;
