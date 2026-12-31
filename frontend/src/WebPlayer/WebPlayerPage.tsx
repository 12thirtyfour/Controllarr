import classNames from 'classnames';
import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import { useLocation } from 'react-router-dom';
import Alert from 'Components/Alert';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { icons, kinds, sizes } from 'Helpers/Props';
import { useSinglePlatform } from 'Platform/usePlatform';
import {
  LibretroLauncherConfig,
  loadLocalLibretroConfig,
} from 'Settings/Libretro/LibretroSettings';
import styles from './WebPlayerPage.module.css';

export interface GameLaunchDescriptor {
  gameId: number;
  platformId: number;
  gameTitle: string;
  platformTitle: string;
  platformFolder: string;
  romPath: string;
  romFileName: string;
  hasRomFile: boolean;
  libretroCore: string;
  emulatorJsCore: string;
  supportsWebAssembly: boolean;
  requiresWebAssemblyThreads?: boolean;
  requiresWebGL2?: boolean;
  webAssemblyUnsupportedReason?: string;
  preferredLaunchMode: string;
  shader: string;
  emulatorJsDataPath: string;
  romStreamUrl: string;
  biosStreamUrl: string;
  desktopProtocolUri: string;
  WebPlayerUrl?: string;
  webPlayerUrl: string;
}

interface DesktopLaunchResult {
  success: boolean;
  launchedMode: string;
  message: string;
  descriptor: GameLaunchDescriptor;
}

const SHADER_CHOICES = [
  { key: 'none', label: 'None (Raw Pixels)' },
  { key: 'crt-mattias', label: 'CRT-Mattias' },
  { key: 'crt-easymode', label: 'CRT-EasyMode' },
  { key: 'crt-aperture', label: 'CRT-Aperture' },
  { key: 'crt-geom', label: 'CRT-Geom' },
  { key: 'lcd-grid-v2', label: 'LCD-Grid v2' },
  { key: '2xScaleHQ', label: '2xScaleHQ' },
  { key: 'sabr', label: 'SABR v3.0' },
];

const DEFAULT_EMULATORJS_DATA_PATH = 'https://cdn.emulatorjs.org/stable/data/';
const DEFAULT_EMULATORJS_NIGHTLY_DATA_PATH =
  'https://cdn.emulatorjs.org/nightly/data/';

const NIGHTLY_ONLY_CORES = new Set([
  'bsnes',
  'azahar',
  'freeintv',
  'genesis_plus_gx_wide',
]);

interface PlatformCoreGroup {
  matchTokens: string[];
  cores: { key: string; label: string }[];
}

const WASM_CORE_GROUPS: PlatformCoreGroup[] = [
  {
    matchTokens: ['snes', 'super nintendo', 'super famicom', 'sfc'],
    cores: [
      { key: 'snes9x', label: 'snes9x (Fast / Balanced)' },
      { key: 'bsnes', label: 'bsnes (Cycle-Accurate)' },
    ],
  },
  {
    matchTokens: ['gba', 'game boy advance'],
    cores: [
      { key: 'mgba', label: 'mgba (Accurate)' },
      { key: 'vba_next', label: 'vba_next (Fast)' },
    ],
  },
  {
    matchTokens: ['ps1', 'psx', 'playstation', 'sony playstation'],
    cores: [
      { key: 'pcsx_rearmed', label: 'pcsx_rearmed (Fast)' },
      { key: 'mednafen_psx_hw', label: 'mednafen_psx_hw (Accurate)' },
    ],
  },
  {
    matchTokens: ['n64', 'nintendo 64'],
    cores: [
      { key: 'mupen64plus_next', label: 'mupen64plus_next (Default)' },
      { key: 'parallel_n64', label: 'parallel_n64 (Alternate)' },
    ],
  },
  {
    matchTokens: ['nes', 'famicom', 'nintendo entertainment system'],
    cores: [
      { key: 'fceumm', label: 'fceumm (High Compatibility)' },
      { key: 'nestopia', label: 'nestopia (Cycle-Accurate)' },
    ],
  },
  {
    matchTokens: [
      'genesis',
      'mega drive',
      'megadrive',
      'sega cd',
      'master system',
      'game gear',
    ],
    cores: [
      { key: 'genesis_plus_gx', label: 'genesis_plus_gx (Accurate)' },
      { key: 'picodrive', label: 'picodrive (Fast / 32X)' },
    ],
  },
  {
    matchTokens: ['game boy color', 'game boy', 'gbc', 'gb'],
    cores: [
      { key: 'gambatte', label: 'gambatte (Accurate)' },
      { key: 'mgba', label: 'mgba (Unified GB/GBA)' },
    ],
  },
  {
    matchTokens: ['nintendo ds', 'nds', 'dsi'],
    cores: [
      { key: 'melonds', label: 'melonds (Accurate)' },
      { key: 'desmume', label: 'desmume (Classic)' },
      { key: 'desmume2015', label: 'desmume2015 (Fast)' },
    ],
  },
];

function getAvailableWasmCores(
  descriptor: GameLaunchDescriptor | undefined,
  activeCore: string
): { key: string; label: string }[] {
  if (!descriptor || !descriptor.supportsWebAssembly) {
    return [];
  }

  const haystack = [
    descriptor.platformFolder,
    descriptor.platformTitle,
    descriptor.emulatorJsCore,
  ]
    .filter(Boolean)
    .join(' ')
    .toLowerCase();

  // Avoid matching PS2/PS3/PSP as PlayStation (PS1) or SNES as NES
  const isPsOther =
    haystack.includes('playstation 2') ||
    haystack.includes('playstation 3') ||
    haystack.includes('playstation portable') ||
    haystack.includes('ps2') ||
    haystack.includes('ps3') ||
    haystack.includes('psp');

  let matchedGroup: PlatformCoreGroup | undefined = undefined;

  for (const group of WASM_CORE_GROUPS) {
    if (!(group.matchTokens.includes('ps1') && isPsOther)) {
      const tokenHit = group.matchTokens.some((token) => {
        if (token === 'gb' || token === 'nes') {
          const regex = new RegExp(`(^|[^a-z0-9])${token}([^a-z0-9]|$)`, 'i');
          return regex.test(haystack);
        }

        return haystack.includes(token);
      });

      if (tokenHit) {
        matchedGroup = group;
        break;
      }
    }
  }

  if (!matchedGroup) {
    const normalizedCore = (
      activeCore ||
      descriptor.libretroCore ||
      ''
    ).toLowerCase();
    matchedGroup = WASM_CORE_GROUPS.find((group) =>
      group.cores.some((c) => c.key === normalizedCore)
    );
  }

  if (!matchedGroup) {
    return [];
  }

  const options = [...matchedGroup.cores];
  const currentKey = activeCore || descriptor.libretroCore;

  if (
    currentKey &&
    !options.some((c) => c.key.toLowerCase() === currentKey.toLowerCase())
  ) {
    options.unshift({ key: currentKey, label: currentKey });
  }

  return options;
}

function safeJsonForScript(value: unknown): string {
  return JSON.stringify(value)
    .replace(/</g, '\\u003c')
    .replace(/>/g, '\\u003e')
    .replace(/&/g, '\\u0026')
    .replace(/\u2028/g, '\\u2028')
    .replace(/\u2029/g, '\\u2029');
}

function escapeHtmlAttr(value: string): string {
  return value
    .replace(/&/g, '&amp;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;');
}

function sanitizeDataPath(raw: string): string {
  const trimmed = (raw || '').trim();

  if (!trimmed || /["'<>`\s]/.test(trimmed)) {
    return DEFAULT_EMULATORJS_DATA_PATH;
  }

  if (
    /^https?:\/\//i.test(trimmed) ||
    (trimmed.startsWith('/') && !trimmed.startsWith('//'))
  ) {
    return trimmed.replace(/\/?$/, '/');
  }

  return DEFAULT_EMULATORJS_DATA_PATH;
}

function WebPlayerPage() {
  const location = useLocation();
  const searchParams = useMemo(
    () => new URLSearchParams(location.search),
    [location.search]
  );

  const gameIdParam = Number(searchParams.get('gameId') || '0');
  const romFileIdParam = Number(searchParams.get('romFileId') || '0');
  const romQueryParam = searchParams.get('rom') || '';
  const platformQueryParam = searchParams.get('platform') || '';
  const coreQueryParam = searchParams.get('core') || '';
  const localConfig = useMemo(() => loadLocalLibretroConfig(), []);

  const [selectedCore, setSelectedCore] = useState<string>(coreQueryParam);
  const [pendingCore, setPendingCore] = useState<string | null>(null);
  const [selectedShader, setSelectedShader] = useState<string>(
    localConfig.defaultShader || 'none'
  );
  const [pendingShader, setPendingShader] = useState<string | null>(null);
  const [desktopLaunchMessage, setDesktopLaunchMessage] = useState<
    string | null
  >(null);

  const descriptorQueryParams = useMemo(() => {
    const params: Record<string, string | number> = {};

    if (romFileIdParam > 0) {
      params.romFileId = romFileIdParam;
    }

    if (platformQueryParam) {
      params.platformFolder = platformQueryParam;
    }

    if (romQueryParam) {
      params.romPath = romQueryParam;
    }

    return params;
  }, [platformQueryParam, romFileIdParam, romQueryParam]);

  const { data: descriptor, isLoading } = useApiQuery<GameLaunchDescriptor>({
    path: `/gamelauncher/${gameIdParam}`,
    queryParams: descriptorQueryParams,
    queryOptions: {
      enabled: gameIdParam > 0 || romFileIdParam > 0 || Boolean(romQueryParam),
    },
  });

  const { data: remoteConfig } = useApiQuery<LibretroLauncherConfig>({
    path: '/gamelauncher/config',
  });

  const effectiveConfig = remoteConfig ?? localConfig;

  const appliedDescriptorKeyRef = useRef<string | null>(null);

  useEffect(() => {
    if (!descriptor) {
      return;
    }

    const descriptorKey = `${descriptor.gameId}:${descriptor.romPath}:${descriptor.libretroCore}:${descriptor.shader}`;

    if (appliedDescriptorKeyRef.current === descriptorKey) {
      return;
    }

    appliedDescriptorKeyRef.current = descriptorKey;

    if (!coreQueryParam) {
      setSelectedCore(descriptor.libretroCore || 'snes9x');
    }

    if (descriptor.shader && selectedShader === 'none') {
      setSelectedShader(descriptor.shader);
    }
  }, [coreQueryParam, descriptor, selectedShader]);

  const { mutate: triggerDesktopLaunch, isPending: isLaunchingDesktop } =
    useApiMutation<DesktopLaunchResult, void>({
      path: `/gamelauncher/${descriptor?.gameId || gameIdParam}/launch`,
      method: 'POST',
      queryParams: descriptorQueryParams,
      mutationOptions: {
        onSuccess: (res) => {
          setDesktopLaunchMessage(res.message);
        },
      },
    });

  const handleLaunchDesktopPress = useCallback(() => {
    triggerDesktopLaunch();
  }, [triggerDesktopLaunch]);

  const handleProtocolPress = useCallback(() => {
    if (descriptor?.desktopProtocolUri) {
      window.location.href = descriptor.desktopProtocolUri;
    }
  }, [descriptor]);

  const platform = useSinglePlatform(descriptor?.platformId ?? 0);
  const backToLibraryPath = platform?.titleSlug
    ? `/platforms/${platform.titleSlug}`
    : '/platforms';

  const needsThreads = Boolean(descriptor?.requiresWebAssemblyThreads);
  const isCrossOriginIsolated =
    typeof window !== 'undefined' &&
    Boolean(window.crossOriginIsolated) &&
    typeof SharedArrayBuffer !== 'undefined';

  const isEmulatorRunning = Boolean(
    descriptor?.hasRomFile &&
      descriptor?.supportsWebAssembly &&
      effectiveConfig.enableWebPlayer &&
      (!needsThreads || isCrossOriginIsolated)
  );

  const activeCore = selectedCore || descriptor?.libretroCore || 'auto';
  const availableWasmCores = useMemo(
    () => getAvailableWasmCores(descriptor, activeCore),
    [activeCore, descriptor]
  );

  const handleCoreSelectChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      const nextCore = e.target.value;

      if (nextCore === activeCore) {
        return;
      }

      if (isEmulatorRunning) {
        setPendingCore(nextCore);
        return;
      }

      setSelectedCore(nextCore);
    },
    [activeCore, isEmulatorRunning]
  );

  const handleConfirmCoreChange = useCallback(() => {
    if (pendingCore !== null) {
      setSelectedCore(pendingCore);
      setPendingCore(null);
    }
  }, [pendingCore]);

  const handleCancelCoreChange = useCallback(() => {
    setPendingCore(null);
  }, []);

  const handleShaderSelectChange = useCallback(
    (e: React.ChangeEvent<HTMLSelectElement>) => {
      const nextShader = e.target.value;

      if (nextShader === selectedShader) {
        return;
      }

      if (isEmulatorRunning) {
        setPendingShader(nextShader);
        return;
      }

      setSelectedShader(nextShader);
    },
    [isEmulatorRunning, selectedShader]
  );

  const handleConfirmShaderChange = useCallback(() => {
    if (pendingShader !== null) {
      setSelectedShader(pendingShader);
      setPendingShader(null);
    }
  }, [pendingShader]);

  const handleCancelShaderChange = useCallback(() => {
    setPendingShader(null);
  }, []);

  const apiKey = window.Controllarr?.apiKey ?? '';
  const urlBase = window.Controllarr?.urlBase ?? '';

  const romStreamUrl = useMemo(() => {
    if (!descriptor) {
      return '';
    }

    const baseStream =
      descriptor.romStreamUrl ||
      `/api/v5/gamelauncher/${descriptor.gameId}/rom`;
    const separator = baseStream.includes('?') ? '&' : '?';
    const relativeUrl = `${urlBase}${baseStream}${
      apiKey ? `${separator}apikey=${encodeURIComponent(apiKey)}` : ''
    }`;

    if (/^https?:\/\//i.test(relativeUrl)) {
      return relativeUrl;
    }

    const origin =
      typeof window !== 'undefined' && window.location?.origin
        ? window.location.origin
        : '';

    return `${origin}${relativeUrl.startsWith('/') ? '' : '/'}${relativeUrl}`;
  }, [apiKey, descriptor, urlBase]);

  const biosStreamUrl = useMemo(() => {
    if (!descriptor?.biosStreamUrl) {
      return '';
    }

    const baseStream = descriptor.biosStreamUrl;
    const separator = baseStream.includes('?') ? '&' : '?';
    const relativeUrl = `${urlBase}${baseStream}${
      apiKey ? `${separator}apikey=${encodeURIComponent(apiKey)}` : ''
    }`;

    if (/^https?:\/\//i.test(relativeUrl)) {
      return relativeUrl;
    }

    const origin =
      typeof window !== 'undefined' && window.location?.origin
        ? window.location.origin
        : '';

    return `${origin}${relativeUrl.startsWith('/') ? '' : '/'}${relativeUrl}`;
  }, [apiKey, descriptor, urlBase]);

  const playerSrcDoc = useMemo(() => {
    if (!descriptor || !descriptor.hasRomFile) {
      return '';
    }

    const isCoreOverridden =
      Boolean(selectedCore) &&
      selectedCore.toLowerCase() !==
        (descriptor.libretroCore || '').toLowerCase();
    const ejsCore = isCoreOverridden
      ? selectedCore
      : descriptor.emulatorJsCore || selectedCore || 'snes';

    const configuredDataPath = (effectiveConfig.emulatorJsDataPath || '')
      .trim()
      .replace(/\/+$/, '');
    const isUsingDefaultStablePath =
      !configuredDataPath ||
      configuredDataPath.toLowerCase() ===
        DEFAULT_EMULATORJS_DATA_PATH.replace(/\/+$/, '').toLowerCase();
    let rawDataPath =
      isUsingDefaultStablePath && descriptor.emulatorJsDataPath
        ? descriptor.emulatorJsDataPath
        : effectiveConfig.emulatorJsDataPath ||
          descriptor.emulatorJsDataPath ||
          DEFAULT_EMULATORJS_DATA_PATH;

    if (
      NIGHTLY_ONLY_CORES.has(ejsCore.toLowerCase()) &&
      rawDataPath.trim().replace(/\/+$/, '').toLowerCase() ===
        DEFAULT_EMULATORJS_DATA_PATH.replace(/\/+$/, '').toLowerCase()
    ) {
      rawDataPath = DEFAULT_EMULATORJS_NIGHTLY_DATA_PATH;
    }

    const dataPath = sanitizeDataPath(rawDataPath);
    const safeTitle = (descriptor.gameTitle || 'ROM').replace(/["<>]/g, '');
    const shaderValue = selectedShader === 'none' ? '' : selectedShader;
    const shaderLine = shaderValue
      ? `window.EJS_shader = ${safeJsonForScript(shaderValue)};`
      : '';
    const biosLine = biosStreamUrl
      ? `window.EJS_biosUrl = ${safeJsonForScript(biosStreamUrl)};`
      : '';
    const threadsLine = needsThreads ? 'window.EJS_threads = true;' : '';
    const originHref =
      typeof window !== 'undefined' && window.location?.origin
        ? `${window.location.origin}/`
        : '/';

    return `<!DOCTYPE html>
<html>
<head>
  <meta charset="utf-8" />
  <base href="${escapeHtmlAttr(originHref)}" />
  <title>${escapeHtmlAttr(safeTitle)} - Controllarr Libretro Player</title>
  <style>
    html, body {
      margin: 0;
      padding: 0;
      width: 100%;
      height: 100%;
      background-color: #050608;
      overflow: hidden;
    }
    #game {
      width: 100%;
      height: 100%;
    }
  </style>
</head>
<body>
  <div id="game"></div>
  <script>
    window.EJS_player = '#game';
    window.EJS_core = ${safeJsonForScript(ejsCore)};
    window.EJS_gameName = ${safeJsonForScript(safeTitle)};
    window.EJS_gameUrl = ${safeJsonForScript(romStreamUrl)};
    window.EJS_pathtodata = ${safeJsonForScript(dataPath)};
    window.EJS_color = '#00a8e8';
    window.EJS_startOnLoaded = true;
    ${threadsLine}
    ${biosLine}
    ${shaderLine}
  </script>
  <script src="${escapeHtmlAttr(dataPath)}loader.js"></script>
</body>
</html>`;
  }, [
    biosStreamUrl,
    descriptor,
    effectiveConfig.emulatorJsDataPath,
    needsThreads,
    romStreamUrl,
    selectedCore,
    selectedShader,
  ]);

  if (isLoading) {
    return (
      <PageContent title="Libretro Web Player">
        <PageContentBody>
          <LoadingIndicator />
        </PageContentBody>
      </PageContent>
    );
  }

  let bodyContent: React.ReactNode = null;

  if (!descriptor || !descriptor.hasRomFile) {
    bodyContent = (
      <div className={styles.emptyStateCard}>
        <Icon name={icons.WARNING} size={32} />
        <h2 className={styles.emptyStateTitle}>
          No Downloaded ROM File Available on Disk
        </h2>
        <p className={styles.emptyStateText}>
          This game does not have an imported ROM file on disk yet, or the file
          could not be located at{' '}
          <code>{descriptor?.romPath || 'the expected library path'}</code>.
          Download or import a verified ROM first to launch it in Libretro, or
          configure your local RetroArch paths in Libretro Settings.
        </p>
        <div className={styles.emptyStateActions}>
          <Link
            className={classNames(
              styles.actionButton,
              styles.primaryActionButton
            )}
            to={backToLibraryPath}
          >
            Return to Library
          </Link>
          <Link className={styles.actionButton} to="/settings/libretro">
            Configure Libretro &amp; RetroArch
          </Link>
        </div>
      </div>
    );
  } else if (
    descriptor.supportsWebAssembly &&
    effectiveConfig.enableWebPlayer &&
    needsThreads &&
    !isCrossOriginIsolated
  ) {
    bodyContent = (
      <div className={styles.emptyStateCard}>
        <Icon name={icons.WARNING} size={32} />
        <h2 className={styles.emptyStateTitle}>
          Secure Context Required for {descriptor.platformTitle} (
          {descriptor.libretroCore})
        </h2>
        <p className={styles.emptyStateText}>
          {descriptor.platformTitle} ({descriptor.libretroCore}) requires
          browser <code>SharedArrayBuffer</code> multi-threading in EmulatorJS,
          which is only available over <strong>HTTPS</strong> or{' '}
          <strong>localhost</strong>. Open Controllarr via HTTPS/localhost, or
          launch this game in Desktop RetroArch below.
        </p>
        <div className={styles.emptyStateActions}>
          <button
            type="button"
            className={classNames(
              styles.actionButton,
              styles.primaryActionButton
            )}
            onClick={handleLaunchDesktopPress}
          >
            <Icon name={icons.PLAY} size={13} />
            <span>Launch in Desktop RetroArch</span>
          </button>
          <button
            type="button"
            className={styles.actionButton}
            onClick={handleProtocolPress}
          >
            <span>Open via controllarr:// Protocol</span>
          </button>
          <Link className={styles.actionButton} to="/settings/libretro">
            Configure Libretro Settings
          </Link>
        </div>
      </div>
    );
  } else if (
    descriptor.supportsWebAssembly &&
    effectiveConfig.enableWebPlayer
  ) {
    bodyContent = (
      <div className={styles.playerFrameWrapper}>
        <iframe
          key={`${descriptor.gameId}-${descriptor.romFileName}-${selectedCore}-${selectedShader}`}
          title={`${descriptor.gameTitle} Libretro WebPlayer`}
          className={styles.playerIframe}
          srcDoc={playerSrcDoc}
          sandbox="allow-scripts allow-same-origin allow-pointer-lock allow-downloads"
          allow="autoplay; fullscreen; gamepad"
        />
      </div>
    );
  } else {
    const desktopReasonMessage = effectiveConfig.enableWebPlayer
      ? descriptor.webAssemblyUnsupportedReason ||
        `${descriptor.platformTitle} uses the native "${descriptor.libretroCore}" core, which requires Desktop RetroArch or a standalone hardware-accelerated emulator.`
      : 'The In-Browser Libretro Web Player is currently disabled in Settings -> Libretro.';

    bodyContent = (
      <div className={styles.emptyStateCard}>
        <Icon name={icons.QUICK} size={32} />
        <h2 className={styles.emptyStateTitle}>
          Desktop Libretro / RetroArch Core Required ({descriptor.libretroCore})
        </h2>
        <p className={styles.emptyStateText}>{desktopReasonMessage}</p>
        <div className={styles.emptyStateActions}>
          <button
            type="button"
            className={classNames(
              styles.actionButton,
              styles.primaryActionButton
            )}
            onClick={handleLaunchDesktopPress}
          >
            <Icon name={icons.PLAY} size={13} />
            <span>Launch in Desktop RetroArch</span>
          </button>
          <button
            type="button"
            className={styles.actionButton}
            onClick={handleProtocolPress}
          >
            <span>Open via controllarr:// Protocol</span>
          </button>
          <Link className={styles.actionButton} to="/settings/libretro">
            Configure Libretro Settings
          </Link>
        </div>
      </div>
    );
  }

  return (
    <PageContent
      title={
        descriptor?.gameTitle
          ? `${descriptor.gameTitle} - Libretro Player`
          : 'Libretro Player'
      }
    >
      <PageContentBody>
        <div className={styles.container}>
          <div className={styles.headerBar}>
            <div className={styles.titleGroup}>
              <div className={styles.titleRow}>
                <Icon name={icons.PLAY} size={18} />
                <h1 className={styles.gameTitle}>
                  {descriptor?.gameTitle || `Game #${gameIdParam}`}
                </h1>
                {descriptor?.platformTitle ? (
                  <Label kind={kinds.INFO} size={sizes.MEDIUM}>
                    {descriptor.platformTitle}
                  </Label>
                ) : null}
                {availableWasmCores.length > 1 ? (
                  <div className={styles.controlItem}>
                    <span className={styles.controlLabel}>Core:</span>
                    <select
                      className={styles.selectControl}
                      aria-label="EmulatorJS Core"
                      value={activeCore}
                      onChange={handleCoreSelectChange}
                    >
                      {availableWasmCores.map((coreOption) => (
                        <option key={coreOption.key} value={coreOption.key}>
                          {coreOption.label}
                        </option>
                      ))}
                    </select>
                  </div>
                ) : (
                  <Label
                    kind={
                      descriptor?.supportsWebAssembly
                        ? kinds.SUCCESS
                        : kinds.WARNING
                    }
                    size={sizes.SMALL}
                  >
                    Core: {activeCore}
                  </Label>
                )}
              </div>
              <div className={styles.subInfo}>
                {descriptor?.romFileName
                  ? `ROM File: ${descriptor.romFileName}`
                  : 'No local ROM file attached yet'}
                {effectiveConfig.persistBatterySaves
                  ? ` · Saves: ${
                      effectiveConfig.saveLocationMode === 'centralized' &&
                      effectiveConfig.savesDirectory
                        ? effectiveConfig.savesDirectory
                        : 'Alongside ROMs'
                    }`
                  : null}
              </div>
            </div>

            <div className={styles.controlsRow}>
              <div className={styles.controlItem}>
                <span className={styles.controlLabel}>Shader:</span>
                <select
                  className={styles.selectControl}
                  value={selectedShader}
                  onChange={handleShaderSelectChange}
                >
                  {SHADER_CHOICES.map((s) => (
                    <option key={s.key} value={s.key}>
                      {s.label}
                    </option>
                  ))}
                </select>
              </div>

              <button
                type="button"
                className={classNames(
                  styles.actionButton,
                  styles.primaryActionButton
                )}
                disabled={isLaunchingDesktop}
                onClick={handleLaunchDesktopPress}
              >
                <Icon name={icons.EXTERNAL_LINK} size={13} />
                <span>Launch Desktop RetroArch</span>
              </button>

              {descriptor?.desktopProtocolUri ? (
                <button
                  type="button"
                  className={styles.actionButton}
                  onClick={handleProtocolPress}
                >
                  <Icon name={icons.QUICK} size={13} />
                  <span>controllarr:// URI</span>
                </button>
              ) : null}

              <Link
                className={styles.actionButton}
                to="/export-sd?tab=savesync"
              >
                <Icon name={icons.SAVE} size={13} />
                <span>Save Sync / Export Saves</span>
              </Link>

              <Link className={styles.actionButton} to="/settings/libretro">
                <Icon name={icons.SETTINGS} size={13} />
                <span>Libretro Settings</span>
              </Link>

              <Link className={styles.actionButton} to={backToLibraryPath}>
                <Icon name={icons.ARROW_LEFT} size={13} />
                <span>Back to Library</span>
              </Link>
            </div>
          </div>

          {desktopLaunchMessage ? (
            <Alert kind={kinds.INFO}>{desktopLaunchMessage}</Alert>
          ) : null}

          {bodyContent}
        </div>
      </PageContentBody>

      <ConfirmModal
        isOpen={pendingCore !== null}
        kind={kinds.WARNING}
        title="Switch Emulator Core & Reload?"
        message={`Switching core from "${activeCore}" to "${
          pendingCore ?? ''
        }" reloads the in-browser emulator and will discard any unsaved in-game progress. Continue?`}
        confirmLabel="Switch Core & Reload"
        onConfirm={handleConfirmCoreChange}
        onCancel={handleCancelCoreChange}
      />

      <ConfirmModal
        isOpen={pendingShader !== null}
        kind={kinds.WARNING}
        title="Change Shader & Reload Emulator?"
        message="Changing the shader reloads the in-browser emulator and will discard any unsaved in-game progress. Continue?"
        confirmLabel="Reload with Shader"
        onConfirm={handleConfirmShaderChange}
        onCancel={handleCancelShaderChange}
      />
    </PageContent>
  );
}

export default WebPlayerPage;
