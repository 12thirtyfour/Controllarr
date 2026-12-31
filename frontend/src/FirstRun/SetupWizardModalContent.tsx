import classNames from 'classnames';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import Alert from 'Components/Alert';
import CheckInput from 'Components/Form/CheckInput';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PathInput from 'Components/Form/PathInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import SpinnerButton from 'Components/Link/SpinnerButton';
import SpinnerErrorButton from 'Components/Link/SpinnerErrorButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { icons, inputTypes, kinds } from 'Helpers/Props';
import useRootFolders, { useAddRootFolder } from 'RootFolder/useRootFolders';
import AuthenticationMethodSettings from 'Settings/General/AuthenticationMethodSettings';
import {
  authenticationMethodOptions,
  authenticationRequiredOptions,
} from 'Settings/General/SecuritySettings';
import { useManageGeneralSettings } from 'Settings/General/useGeneralSettings';
import {
  IndexerModel,
  useIndexers,
  useIndexerSchema,
} from 'Settings/Indexers/useIndexers';
import { useManageNamingSettings } from 'Settings/MediaManagement/Naming/useNamingSettings';
import {
  DEFAULT_SETTINGS as DEFAULT_METADATA_SETTINGS,
  mergeWithDefaults,
  MetadataScraperConfig,
  UnifiedMetadataSettings,
} from 'Settings/Metadata/MetadataSettingsTypes';
import {
  useSaveUiSettings,
  useUiSettingsValues,
} from 'Settings/UI/useUiSettings';
import { useSaveProviderSettings } from 'Settings/useProviderSettings';
import { useSystemStatusData } from 'System/Status/useSystemStatus';
import { InputChanged } from 'typings/inputs';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import styles from './SetupWizardModal.module.css';

interface SetupWizardModalContentProps {
  isFirstRun?: boolean;
  onModalClose: () => void;
}

interface SmartImportScanResult {
  scanId?: string;
  totalFilesScanned: number;
  verifiedCount: number;
  duplicateCount: number;
  unverifiedCount: number;
  platforms: Array<{
    platformSlug: string;
    platformName: string;
    verifiedCount: number;
    isNewPlatform: boolean;
  }>;
}

interface SmartImportExecuteResult {
  importedCount: number;
  platformsProvisionedCount: number;
  skippedDuplicateCount: number;
  skippedUnverifiedCount: number;
  failedCount: number;
}

const STEPS = [
  { id: 'security', title: 'Security & Access' },
  { id: 'library', title: 'Library & Renaming' },
  { id: 'ia-keys', title: 'Internet Archive Keys' },
  { id: 'preferred-archives', title: 'Preferred Archives' },
  { id: 'metadata', title: 'Metadata Scrapers' },
  { id: 'smart-import', title: 'Import Library' },
  { id: 'summary', title: 'Summary' },
] as const;

const CONSOLE_REGION_OPTIONS = [
  { key: 'US', value: 'North America / USA (NES, Genesis, TurboGrafx-16)' },
  { key: 'EU', value: 'Europe / PAL (NES, Mega Drive, TurboGrafx)' },
  { key: 'JP', value: 'Japan / NTSC-J (Famicom, Mega Drive, PC Engine)' },
];

const RECOMMENDED_ARCHIVES = [
  'https://archive.org/details/htgdb-gamepacks',
  'https://archive.org/details/ni-roms',
];

function getFieldValue(
  indexer: IndexerModel | undefined,
  name: string
): unknown {
  return indexer?.fields?.find(
    (field) => field.name.toLowerCase() === name.toLowerCase()
  )?.value;
}

function parseArchiveUrls(value: unknown): string[] {
  if (Array.isArray(value)) {
    return value
      .map((item) => String(item).trim())
      .filter((item) => item.length > 0);
  }

  if (typeof value === 'string') {
    return value
      .split(/[,\r\n]+/)
      .map((item) => item.trim())
      .filter((item) => item.length > 0);
  }

  return [];
}

function applyIndexerFields(
  indexer: IndexerModel,
  updates: Record<string, unknown>
): IndexerModel {
  const lowered = new Map(
    Object.entries(updates).map(([key, val]) => [key.toLowerCase(), val])
  );

  return {
    ...indexer,
    fields: indexer.fields.map((field) => {
      const key = field.name.toLowerCase();

      if (lowered.has(key)) {
        return {
          ...field,
          value: lowered.get(key) as never,
        };
      }

      return field;
    }),
  };
}

function updateScraperField(
  scrapers: MetadataScraperConfig[],
  id: string,
  patch: Partial<MetadataScraperConfig>
): MetadataScraperConfig[] {
  return scrapers.map((s) => (s.id === id ? { ...s, ...patch } : s));
}

interface ArchivePresetButtonProps {
  url: string;
  isAdded: boolean;
  onAdd: (url: string) => void;
}

function ArchivePresetButton({
  url,
  isAdded,
  onAdd,
}: ArchivePresetButtonProps) {
  const handlePress = useCallback(() => {
    onAdd(url);
  }, [onAdd, url]);

  return (
    <Button size="small" isDisabled={isAdded} onPress={handlePress}>
      {isAdded ? `Added: ${url}` : `+ Add ${url}`}
    </Button>
  );
}

interface ArchiveRowProps {
  url: string;
  onRemove: (url: string) => void;
}

function ArchiveRow({ url, onRemove }: ArchiveRowProps) {
  const handleRemove = useCallback(() => {
    onRemove(url);
  }, [onRemove, url]);

  return (
    <div className={styles.listItem}>
      <span>{url}</span>
      <IconButton
        name={icons.REMOVE}
        title={`Remove ${url}`}
        aria-label={`Remove ${url}`}
        onPress={handleRemove}
      />
    </div>
  );
}

function SetupWizardModalContent({
  isFirstRun = false,
  onModalClose,
}: SetupWizardModalContentProps) {
  const navigate = useNavigate();
  const [step, setStep] = useState(0);
  const saveUiSettings = useSaveUiSettings();
  const uiSettings = useUiSettingsValues();
  const systemStatus = useSystemStatusData();
  const [consoleRegion, setConsoleRegion] = useState<string>(
    () => uiSettings?.consoleRegion || 'US'
  );

  useEffect(() => {
    if (uiSettings?.consoleRegion) {
      setConsoleRegion(uiSettings.consoleRegion);
    }
  }, [uiSettings?.consoleRegion]);

  const {
    settings: generalSettings,
    isFetched: isGeneralFetched,
    error: generalError,
    isSaving: isSavingGeneral,
    saveError: generalSaveError,
    hasPendingChanges: hasGeneralPendingChanges,
    saveSettingsAsync: saveGeneralSettingsAsync,
    updateSetting: updateGeneralSetting,
  } = useManageGeneralSettings();

  const {
    settings: namingSettings,
    hasPendingChanges: hasNamingPendingChanges,
    isSaving: isSavingNaming,
    saveSettings: saveNamingSettings,
    updateSetting: updateNamingSetting,
  } = useManageNamingSettings();

  const { data: rootFolders = [] } = useRootFolders();
  const {
    addRootFolderAsync,
    isAdding: isAddingRootFolder,
    addError: addRootFolderError,
  } = useAddRootFolder();

  const { data: indexers = [] } = useIndexers();
  const { schema: indexerSchemas = [] } = useIndexerSchema(true);
  const existingIaIndexer = useMemo(
    () =>
      indexers.find(
        (idx) =>
          idx.implementation?.toLowerCase() === 'internetarchiveindexer' ||
          idx.name?.toLowerCase().includes('internet archive')
      ),
    [indexers]
  );
  const iaSchema = useMemo(
    () =>
      indexerSchemas.find(
        (idx: IndexerModel) =>
          idx.implementation?.toLowerCase() === 'internetarchiveindexer'
      ),
    [indexerSchemas]
  );

  const { save: saveIaIndexer, isSaving: isSavingIaIndexer } =
    useSaveProviderSettings<IndexerModel>(
      existingIaIndexer?.id ?? 0,
      '/indexer'
    );

  const [s3AccessKey, setS3AccessKey] = useState('');
  const [s3SecretKey, setS3SecretKey] = useState('');
  const [requireS3Creds, setRequireS3Creds] = useState(false);
  const [preferredArchives, setPreferredArchives] =
    useState<string[]>(RECOMMENDED_ARCHIVES);
  const [newArchiveInput, setNewArchiveInput] = useState('');
  const [iaHydrated, setIaHydrated] = useState(false);

  useEffect(() => {
    if (iaHydrated) {
      return;
    }

    const source = existingIaIndexer ?? iaSchema;

    if (!source) {
      return;
    }

    const access = String(getFieldValue(source, 's3AccessKey') ?? '');
    const secret = String(getFieldValue(source, 's3SecretKey') ?? '');
    const reqCreds = Boolean(getFieldValue(source, 'requireCredentials'));
    const urls = parseArchiveUrls(
      getFieldValue(source, 'primaryArchiveUrls') ??
        getFieldValue(source, 'collections')
    );

    setS3AccessKey(access);
    setS3SecretKey(secret);
    setRequireS3Creds(reqCreds);

    if (urls.length > 0) {
      setPreferredArchives(urls);
    }

    setIaHydrated(true);
  }, [existingIaIndexer, iaHydrated, iaSchema]);

  const { data: serverMetadataSettings } = useApiQuery<UnifiedMetadataSettings>(
    {
      path: '/gamemetadata/settings',
    }
  );
  const [metadataSettings, setMetadataSettings] =
    useState<UnifiedMetadataSettings>(DEFAULT_METADATA_SETTINGS);
  const [metadataHydrated, setMetadataHydrated] = useState(false);

  useEffect(() => {
    if (serverMetadataSettings && !metadataHydrated) {
      setMetadataSettings(mergeWithDefaults(serverMetadataSettings));
      setMetadataHydrated(true);
    }
  }, [metadataHydrated, serverMetadataSettings]);

  const {
    mutateAsync: saveMetadataSettingsAsync,
    isPending: isSavingMetadata,
  } = useApiMutation<UnifiedMetadataSettings, UnifiedMetadataSettings>({
    path: '/gamemetadata/settings',
    method: 'POST',
  });

  const [newRootFolderPath, setNewRootFolderPath] = useState('');
  const [importFolderPath, setImportFolderPath] = useState('');
  const [importMode, setImportMode] = useState<
    'Move' | 'Copy' | 'AdoptInPlace'
  >('Move');
  const [scanResult, setScanResult] = useState<SmartImportScanResult | null>(
    null
  );
  const [importResult, setImportResult] =
    useState<SmartImportExecuteResult | null>(null);

  const {
    mutate: runSmartScan,
    isPending: isScanning,
    error: scanError,
  } = useApiMutation<SmartImportScanResult, { folderPath: string }>({
    path: '/import/smart/scan',
    method: 'POST',
    mutationOptions: {
      onSuccess: (data) => {
        setScanResult(data);
        setImportResult(null);
      },
    },
  });

  const {
    mutate: runSmartImport,
    isPending: isImporting,
    error: importError,
  } = useApiMutation<
    SmartImportExecuteResult,
    {
      folderPath: string;
      rootFolderPath: string;
      mode: 'Move' | 'Copy' | 'AdoptInPlace';
      autoAddMissingPlatforms: boolean;
      scanId?: string;
    }
  >({
    path: '/import/smart/execute',
    method: 'POST',
    mutationOptions: {
      onSuccess: (data) => {
        setImportResult(data);
      },
    },
  });

  const {
    authenticationMethod,
    authenticationRequired,
    username,
    password,
    passwordConfirmation,
    oidcAuthority,
    oidcClientId,
    oidcClientSecret,
    oidcUserIdentifier,
    oidcScopes,
  } = generalSettings;

  const authMethod = String(
    authenticationMethod?.value ?? 'none'
  ).toLowerCase();
  const serverAuthEnabled =
    (systemStatus?.authentication ?? 'none').toLowerCase() !== 'none';
  const authenticationEnabled = authMethod !== 'none' || serverAuthEnabled;

  const onSecurityInputChange = useCallback(
    ({ name, value }: InputChanged) => {
      // @ts-expect-error actions aren't typed
      updateGeneralSetting(name, value);
    },
    [updateGeneralSetting]
  );

  const handleRootFolderChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setNewRootFolderPath(value ?? '');
    },
    []
  );

  const handleRenameGamesChange = useCallback(
    ({ value }: InputChanged<boolean>) => {
      updateNamingSetting('renameGames', Boolean(value));
    },
    [updateNamingSetting]
  );

  const handleImportFolderChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setImportFolderPath(value ?? '');
      setScanResult(null);
      setImportResult(null);
    },
    []
  );

  const effectiveRootPath = useMemo(() => {
    const typed = newRootFolderPath.trim();

    if (typed) {
      return typed;
    }

    return rootFolders[0]?.path ?? '';
  }, [newRootFolderPath, rootFolders]);

  const handleAddRootFolder = useCallback(async (): Promise<boolean> => {
    const trimmed = newRootFolderPath.trim();

    if (!trimmed) {
      return true;
    }

    const alreadyExists = rootFolders.some(
      (rf) => rf.path.toLowerCase() === trimmed.toLowerCase()
    );

    if (alreadyExists) {
      return true;
    }

    try {
      await addRootFolderAsync({ path: trimmed });
      setNewRootFolderPath('');
      return true;
    } catch {
      return false;
    }
  }, [addRootFolderAsync, newRootFolderPath, rootFolders]);

  const handleSaveIaIndexer = useCallback(() => {
    const target = existingIaIndexer ?? iaSchema;

    if (!target) {
      return;
    }

    const updated = applyIndexerFields(
      {
        ...target,
        name: target.name || 'Internet Archive',
        enableRss: target.enableRss ?? true,
        enableAutomaticSearch: target.enableAutomaticSearch ?? true,
        enableInteractiveSearch: target.enableInteractiveSearch ?? true,
      },
      {
        s3AccessKey: s3AccessKey.trim(),
        s3SecretKey: s3SecretKey.trim(),
        requireCredentials: requireS3Creds,
        primaryArchiveUrls: preferredArchives,
      }
    );

    saveIaIndexer(updated, { skipTesting: true, skipValidation: 'all' });
  }, [
    existingIaIndexer,
    iaSchema,
    preferredArchives,
    requireS3Creds,
    s3AccessKey,
    s3SecretKey,
    saveIaIndexer,
  ]);

  const handleNext = useCallback(async () => {
    if (step === 0) {
      if (!authenticationEnabled) {
        return;
      }

      if (hasGeneralPendingChanges) {
        try {
          await saveGeneralSettingsAsync();
        } catch {
          return;
        }
      }

      setStep(1);
      return;
    }

    if (step === 1) {
      const ok = await handleAddRootFolder();

      if (!ok) {
        return;
      }

      if (hasNamingPendingChanges) {
        saveNamingSettings();
      }

      setStep(2);
      return;
    }

    if (step === 2 || step === 3) {
      handleSaveIaIndexer();
      setStep(step + 1);
      return;
    }

    if (step === 4) {
      const ssScraper = metadataSettings.scrapers.find(
        (s) => s.id === 'screenscraper'
      );
      const igdbScraper = metadataSettings.scrapers.find(
        (s) => s.id === 'igdb'
      );
      const tgdbScraper = metadataSettings.scrapers.find(
        (s) => s.id === 'thegamesdb'
      );

      let nextScrapers = [...metadataSettings.scrapers];

      if (ssScraper) {
        nextScrapers = updateScraperField(nextScrapers, 'screenscraper', {
          enabled:
            ssScraper.username.trim().length > 0 &&
            ssScraper.password.trim().length > 0,
        });
      }

      if (igdbScraper) {
        nextScrapers = updateScraperField(nextScrapers, 'igdb', {
          enabled:
            igdbScraper.clientId.trim().length > 0 &&
            igdbScraper.clientSecret.trim().length > 0,
        });
      }

      if (tgdbScraper) {
        nextScrapers = updateScraperField(nextScrapers, 'thegamesdb', {
          enabled: tgdbScraper.apiKey.trim().length > 0,
        });
      }

      const payload: UnifiedMetadataSettings = {
        ...metadataSettings,
        scrapers: nextScrapers,
      };
      setMetadataSettings(payload);

      try {
        await saveMetadataSettingsAsync(payload);
      } catch {
        // Non-blocking in wizard
      }

      setStep(5);
      return;
    }

    setStep((prev) => Math.min(prev + 1, STEPS.length - 1));
  }, [
    authenticationEnabled,
    handleAddRootFolder,
    handleSaveIaIndexer,
    hasGeneralPendingChanges,
    hasNamingPendingChanges,
    metadataSettings,
    saveGeneralSettingsAsync,
    saveMetadataSettingsAsync,
    saveNamingSettings,
    step,
  ]);

  const handleSkip = useCallback(() => {
    setStep((prev) => Math.min(prev + 1, STEPS.length - 1));
  }, []);

  const handleBack = useCallback(() => {
    setStep((prev) => Math.max(prev - 1, 0));
  }, []);

  const handleConsoleRegionChange = useCallback(
    ({ value }: InputChanged<string>) => {
      const nextRegion = String(value || 'US');
      setConsoleRegion(nextRegion);
      saveUiSettings({ consoleRegion: nextRegion });
    },
    [saveUiSettings]
  );

  const handleS3AccessKeyChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setS3AccessKey(value ?? '');
    },
    []
  );

  const handleS3SecretKeyChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setS3SecretKey(value ?? '');
    },
    []
  );

  const handleRequireS3CredsChange = useCallback(
    ({ value }: InputChanged<boolean>) => {
      setRequireS3Creds(Boolean(value));
    },
    []
  );

  const handleNewArchiveInputChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setNewArchiveInput(value ?? '');
    },
    []
  );

  const handleAddArchiveUrl = useCallback((rawUrl: string) => {
    const trimmed = rawUrl.trim();

    if (!trimmed) {
      return;
    }

    setPreferredArchives((prev) =>
      prev.some((u) => u.toLowerCase() === trimmed.toLowerCase())
        ? prev
        : [...prev, trimmed]
    );
  }, []);

  const handleAddTypedArchive = useCallback(() => {
    if (!newArchiveInput.trim()) {
      return;
    }

    handleAddArchiveUrl(newArchiveInput);
    setNewArchiveInput('');
  }, [handleAddArchiveUrl, newArchiveInput]);

  const handleRemoveArchive = useCallback((url: string) => {
    setPreferredArchives((prev) =>
      prev.filter((u) => u.toLowerCase() !== url.toLowerCase())
    );
  }, []);

  const updateScraperText = useCallback(
    (scraperId: string, field: keyof MetadataScraperConfig, value: string) => {
      setMetadataSettings((prev) => ({
        ...prev,
        scrapers: updateScraperField(prev.scrapers, scraperId, {
          [field]: value,
        }),
      }));
    },
    []
  );

  const handleScreenScraperUserChange = useCallback(
    ({ value }: InputChanged<string>) =>
      updateScraperText('screenscraper', 'username', value ?? ''),
    [updateScraperText]
  );

  const handleScreenScraperPassChange = useCallback(
    ({ value }: InputChanged<string>) =>
      updateScraperText('screenscraper', 'password', value ?? ''),
    [updateScraperText]
  );

  const handleScreenScraperDevIdChange = useCallback(
    ({ value }: InputChanged<string>) =>
      updateScraperText('screenscraper', 'devId', value ?? ''),
    [updateScraperText]
  );

  const handleScreenScraperDevPassChange = useCallback(
    ({ value }: InputChanged<string>) =>
      updateScraperText('screenscraper', 'devPassword', value ?? ''),
    [updateScraperText]
  );

  const handleIgdbClientIdChange = useCallback(
    ({ value }: InputChanged<string>) =>
      updateScraperText('igdb', 'clientId', value ?? ''),
    [updateScraperText]
  );

  const handleIgdbClientSecretChange = useCallback(
    ({ value }: InputChanged<string>) =>
      updateScraperText('igdb', 'clientSecret', value ?? ''),
    [updateScraperText]
  );

  const handleTgdbApiKeyChange = useCallback(
    ({ value }: InputChanged<string>) =>
      updateScraperText('thegamesdb', 'apiKey', value ?? ''),
    [updateScraperText]
  );

  const handleFinish = useCallback(
    (destination: 'add' | 'platforms' | 'indexers') => {
      saveUiSettings({ setupWizardCompleted: true });
      onModalClose();

      if (destination === 'add') {
        navigate('/add/new');
      } else if (destination === 'indexers') {
        navigate('/settings/indexers');
      } else {
        navigate('/');
      }
    },
    [navigate, onModalClose, saveUiSettings]
  );

  const handleScanPress = useCallback(() => {
    runSmartScan({ folderPath: importFolderPath.trim() });
  }, [importFolderPath, runSmartScan]);

  const handleImportModeChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setImportMode((value as 'Move' | 'Copy' | 'AdoptInPlace') || 'Move');
    },
    []
  );

  const handleSmartImportPress = useCallback(() => {
    runSmartImport({
      folderPath: importFolderPath.trim(),
      rootFolderPath: effectiveRootPath,
      mode: importMode,
      autoAddMissingPlatforms: true,
      scanId: scanResult?.scanId,
    });
  }, [
    effectiveRootPath,
    importFolderPath,
    importMode,
    runSmartImport,
    scanResult?.scanId,
  ]);

  const handleFinishIndexers = useCallback(() => {
    handleFinish('indexers');
  }, [handleFinish]);

  const handleFinishPlatforms = useCallback(() => {
    handleFinish('platforms');
  }, [handleFinish]);

  const handleFinishAdd = useCallback(() => {
    handleFinish('add');
  }, [handleFinish]);

  const ssScraper = metadataSettings.scrapers.find(
    (s) => s.id === 'screenscraper'
  );
  const igdbScraper = metadataSettings.scrapers.find((s) => s.id === 'igdb');
  const tgdbScraper = metadataSettings.scrapers.find(
    (s) => s.id === 'thegamesdb'
  );

  const renameGamesValue = Boolean(namingSettings?.renameGames?.value);
  const hasIaKeys =
    s3AccessKey.trim().length > 0 && s3SecretKey.trim().length > 0;
  const hasOptionalMetadata =
    Boolean(ssScraper?.username?.trim() && ssScraper?.password?.trim()) ||
    Boolean(
      igdbScraper?.clientId?.trim() && igdbScraper?.clientSecret?.trim()
    ) ||
    Boolean(tgdbScraper?.apiKey?.trim());

  return (
    <ModalContent
      showCloseButton={!isFirstRun || serverAuthEnabled}
      onModalClose={onModalClose}
    >
      <ModalHeader>
        {`Controllarr Setup Wizard — Step ${step + 1} of ${STEPS.length}: ${
          STEPS[step].title
        }`}
      </ModalHeader>

      <ModalBody>
        <div
          className={styles.stepper}
          aria-label={translate('SetupWizardSteps')}
        >
          {STEPS.map((item, index) => (
            <div
              key={item.id}
              className={classNames(
                styles.stepBadge,
                index === step && styles.stepBadgeActive,
                index < step && styles.stepBadgeCompleted
              )}
            >
              <span className={styles.stepNumber}>
                {index < step ? (
                  <Icon name={icons.CHECK} size={11} />
                ) : (
                  index + 1
                )}
              </span>
              <span>{item.title}</span>
            </div>
          ))}
        </div>

        {step === 0 ? (
          <div>
            <Alert kind={authenticationEnabled ? kinds.INFO : kinds.WARNING}>
              {isFirstRun && !serverAuthEnabled
                ? translate('SetupWizardAuthChooseHelp')
                : translate('SetupWizardAuthReviewHelp')}
            </Alert>

            {!isGeneralFetched || generalError ? (
              <LoadingIndicator />
            ) : (
              <div>
                <FormRow>
                  <FormLabel>{translate('AuthenticationMethod')}</FormLabel>
                  <FormInputHelpText
                    text={translate('AuthenticationMethodHelpText')}
                  />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="authenticationMethod"
                    values={authenticationMethodOptions}
                    onChange={onSecurityInputChange}
                    {...authenticationMethod}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AuthenticationRequired')}</FormLabel>
                  <FormInputHelpText
                    text={translate('AuthenticationRequiredHelpText')}
                  />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="authenticationRequired"
                    values={authenticationRequiredOptions}
                    onChange={onSecurityInputChange}
                    {...authenticationRequired}
                  />
                </FormRow>

                <AuthenticationMethodSettings
                  authenticationMethod={authenticationMethod}
                  username={username}
                  password={password}
                  passwordConfirmation={passwordConfirmation}
                  oidcAuthority={oidcAuthority}
                  oidcClientId={oidcClientId}
                  oidcClientSecret={oidcClientSecret}
                  oidcUserIdentifier={oidcUserIdentifier}
                  oidcScopes={oidcScopes}
                  showValidationWarnings={true}
                  onInputChange={onSecurityInputChange}
                />
              </div>
            )}
          </div>
        ) : null}

        {step === 1 ? (
          <div>
            <p className={styles.stepIntro}>
              {translate('SetupWizardLibraryIntro')}
            </p>

            {rootFolders.length > 0 ? (
              <div className={styles.list}>
                {rootFolders.map((rf) => (
                  <div key={rf.id} className={styles.listItem}>
                    <span>{rf.path}</span>
                    {typeof rf.freeSpace === 'number' ? (
                      <span className={styles.listItemMeta}>
                        {translate('SetupWizardFreeSpace', {
                          freeSpace: formatBytes(rf.freeSpace),
                        })}
                      </span>
                    ) : null}
                  </div>
                ))}
              </div>
            ) : null}

            <div className={styles.fieldGroup}>
              <FormLabel>{translate('RootFolderPath')}</FormLabel>
              <div className={styles.inlineRow}>
                <div className={styles.inlineGrow}>
                  <PathInput
                    name="rootFolderPath"
                    value={newRootFolderPath}
                    placeholder="/roms"
                    includeFiles={false}
                    onChange={handleRootFolderChange}
                  />
                </div>
                <SpinnerButton
                  kind={kinds.DEFAULT}
                  isSpinning={isAddingRootFolder}
                  isDisabled={!newRootFolderPath.trim()}
                  onPress={handleAddRootFolder}
                >
                  {translate('AddFolder')}
                </SpinnerButton>
              </div>
            </div>

            {addRootFolderError ? (
              <Alert kind={kinds.DANGER}>
                {translate('SetupWizardAddRootFolderError')}
              </Alert>
            ) : null}

            <div className={styles.fieldGroup}>
              <FormRow>
                <FormLabel>Console Region Naming</FormLabel>
                <FormInputHelpText text="Choose regional console naming across Controllarr (e.g., NES vs. Famicom, Genesis vs. Mega Drive)." />
                <FormInput
                  type={inputTypes.SELECT}
                  name="consoleRegion"
                  value={consoleRegion}
                  values={CONSOLE_REGION_OPTIONS}
                  onChange={handleConsoleRegionChange}
                />
              </FormRow>
            </div>

            <div className={styles.fieldGroup}>
              <FormRow>
                <FormLabel>{translate('RenameGames')}</FormLabel>
                <FormInputHelpText text="Automatically rename imported ROM files to canonical No-Intro / Redump / HTGDB game titles. Recommended before importing your library." />
                <CheckInput
                  name="renameGames"
                  value={renameGamesValue}
                  onChange={handleRenameGamesChange}
                />
              </FormRow>
            </div>
          </div>
        ) : null}

        {step === 2 ? (
          <div>
            <Alert kind={kinds.WARNING}>
              <strong>Internet Archive</strong> is Controllarr&apos;s primary
              built-in ROM acquisition source. S3 API keys are{' '}
              <strong>not required</strong> — anonymous searches and downloads
              work out of the box —{' '}
              <strong>
                but creating a free Internet Archive account and adding your S3
                Access &amp; Secret Keys unlocks login-gated archives, reduces
                rate limiting, and improves download reliability.
              </strong>
            </Alert>

            <div className={styles.fieldGroup}>
              <FormRow>
                <FormLabel>S3 Access Key</FormLabel>
                <FormInputHelpText text="Optional Internet Archive S3 Access Key from archive.org/account/s3.php" />
                <FormInput
                  type={inputTypes.TEXT}
                  name="s3AccessKey"
                  value={s3AccessKey}
                  placeholder="Optional S3 Access Key"
                  onChange={handleS3AccessKeyChange}
                />
              </FormRow>

              <FormRow>
                <FormLabel>S3 Secret Key</FormLabel>
                <FormInputHelpText text="Optional Internet Archive S3 Secret Key" />
                <FormInput
                  type={inputTypes.PASSWORD}
                  name="s3SecretKey"
                  value={s3SecretKey}
                  placeholder="Optional S3 Secret Key"
                  onChange={handleS3SecretKeyChange}
                />
              </FormRow>

              <FormRow>
                <FormLabel>Require S3 Credentials</FormLabel>
                <FormInputHelpText text="Only grab Internet Archive releases when S3 credentials are configured." />
                <CheckInput
                  name="requireS3Creds"
                  value={requireS3Creds}
                  onChange={handleRequireS3CredsChange}
                />
              </FormRow>
            </div>
          </div>
        ) : null}

        {step === 3 ? (
          <div>
            <Alert kind={kinds.INFO}>
              Preferred Archives are <strong>not required</strong> — Controllarr
              automatically searches Internet Archive broadly without any listed
              archives —{' '}
              <strong>
                but adding trusted preservation archives yields faster, cleaner,
                and higher-match results.
              </strong>{' '}
              You can adjust these anytime under{' '}
              <strong>Settings → Indexers → Internet Archive</strong>.
            </Alert>

            <div
              className={styles.inlineRow}
              style={{ flexWrap: 'wrap', marginBottom: 12 }}
            >
              {RECOMMENDED_ARCHIVES.map((url) => (
                <ArchivePresetButton
                  key={url}
                  url={url}
                  isAdded={preferredArchives.some(
                    (u) => u.toLowerCase() === url.toLowerCase()
                  )}
                  onAdd={handleAddArchiveUrl}
                />
              ))}
            </div>

            <div className={styles.fieldGroup}>
              <FormLabel>Add Custom Archive URL or Identifier</FormLabel>
              <div className={styles.inlineRow}>
                <div className={styles.inlineGrow}>
                  <FormInput
                    type={inputTypes.TEXT}
                    name="newArchiveUrl"
                    value={newArchiveInput}
                    placeholder="https://archive.org/details/htgdb-gamepacks"
                    onChange={handleNewArchiveInputChange}
                  />
                </div>
                <Button
                  kind={kinds.DEFAULT}
                  isDisabled={!newArchiveInput.trim()}
                  onPress={handleAddTypedArchive}
                >
                  Add
                </Button>
              </div>
            </div>

            {preferredArchives.length > 0 ? (
              <div className={styles.list}>
                {preferredArchives.map((url) => (
                  <ArchiveRow
                    key={url}
                    url={url}
                    onRemove={handleRemoveArchive}
                  />
                ))}
              </div>
            ) : null}
          </div>
        ) : null}

        {step === 4 ? (
          <div>
            <Alert kind={kinds.INFO}>
              Built-in{' '}
              <strong>MiSTer Update_All (ManualsDB &amp; ArtworkDB)</strong> and{' '}
              <strong>Libretro Thumbnails / LaunchBox</strong> work
              automatically with <strong>no accounts required</strong>.
            </Alert>

            <Alert kind={kinds.WARNING}>
              External metadata APIs enforce strict rate limits and quotas.{' '}
              <strong>ScreenScraper.fr</strong> API v2 requires{' '}
              <strong>
                both your account login AND registered Developer ID / Developer
                Password
              </strong>{' '}
              and caps daily requests. <strong>IGDB</strong> requires Twitch
              Developer credentials, and <strong>TheGamesDB</strong> enforces a
              monthly request allowance.
            </Alert>

            <div className={styles.scraperCard}>
              <div className={styles.scraperHeader}>
                <span>ScreenScraper.fr</span>
                <span className={styles.scraperDescription}>
                  2D/3D Box Art, Screenshots, Videos &amp; Manuals (Dev ID
                  Required)
                </span>
              </div>
              <div className={styles.scraperGrid}>
                <div>
                  <FormLabel>Username</FormLabel>
                  <FormInput
                    type={inputTypes.TEXT}
                    name="ssUsername"
                    value={ssScraper?.username ?? ''}
                    placeholder="ScreenScraper username"
                    onChange={handleScreenScraperUserChange}
                  />
                </div>
                <div>
                  <FormLabel>Password</FormLabel>
                  <FormInput
                    type={inputTypes.PASSWORD}
                    name="ssPassword"
                    value={ssScraper?.password ?? ''}
                    placeholder="ScreenScraper password"
                    onChange={handleScreenScraperPassChange}
                  />
                </div>
                <div>
                  <FormLabel>Developer ID</FormLabel>
                  <FormInput
                    type={inputTypes.TEXT}
                    name="ssDevId"
                    value={ssScraper?.devId ?? ''}
                    placeholder="Developer ID"
                    onChange={handleScreenScraperDevIdChange}
                  />
                </div>
                <div>
                  <FormLabel>Developer Password</FormLabel>
                  <FormInput
                    type={inputTypes.PASSWORD}
                    name="ssDevPassword"
                    value={ssScraper?.devPassword ?? ''}
                    placeholder="Developer Password"
                    onChange={handleScreenScraperDevPassChange}
                  />
                </div>
              </div>
            </div>

            <div className={styles.scraperCard}>
              <div className={styles.scraperHeader}>
                <span>IGDB (Twitch Developer API)</span>
                <span className={styles.scraperDescription}>
                  Synopses, Developers, Genres &amp; Cover Art
                </span>
              </div>
              <div className={styles.scraperGrid}>
                <div>
                  <FormLabel>Twitch Client ID</FormLabel>
                  <FormInput
                    type={inputTypes.TEXT}
                    name="igdbClientId"
                    value={igdbScraper?.clientId ?? ''}
                    placeholder="Twitch Client ID"
                    onChange={handleIgdbClientIdChange}
                  />
                </div>
                <div>
                  <FormLabel>Twitch Client Secret</FormLabel>
                  <FormInput
                    type={inputTypes.PASSWORD}
                    name="igdbClientSecret"
                    value={igdbScraper?.clientSecret ?? ''}
                    placeholder="Twitch Client Secret"
                    onChange={handleIgdbClientSecretChange}
                  />
                </div>
              </div>
            </div>

            <div className={styles.scraperCard}>
              <div className={styles.scraperHeader}>
                <span>TheGamesDB (TGDB)</span>
                <span className={styles.scraperDescription}>
                  Regional Box Art &amp; Screenshots
                </span>
              </div>
              <FormLabel>API Key</FormLabel>
              <FormInput
                type={inputTypes.PASSWORD}
                name="tgdbApiKey"
                value={tgdbScraper?.apiKey ?? ''}
                placeholder="TheGamesDB API Key"
                onChange={handleTgdbApiKeyChange}
              />
            </div>
          </div>
        ) : null}

        {step === 5 ? (
          <div>
            <p className={styles.stepIntro}>
              {translate('SetupWizardSmartImportIntro')} File renaming is
              currently{' '}
              <strong>{renameGamesValue ? 'Enabled' : 'Disabled'}</strong>{' '}
              (configurable in Step 2 or Settings → Media Management).
            </p>

            <div className={styles.fieldGroup}>
              <FormLabel>{translate('SetupWizardExistingRomFolder')}</FormLabel>
              <div className={styles.inlineRow}>
                <div className={styles.inlineGrow}>
                  <PathInput
                    name="importFolderPath"
                    value={importFolderPath}
                    placeholder="/unsorted-roms"
                    includeFiles={false}
                    onChange={handleImportFolderChange}
                  />
                </div>
                <SpinnerButton
                  kind={kinds.DEFAULT}
                  isSpinning={isScanning}
                  isDisabled={!importFolderPath.trim() || isImporting}
                  onPress={handleScanPress}
                >
                  {isScanning
                    ? translate('Scanning')
                    : translate('SetupWizardScanHashes')}
                </SpinnerButton>
              </div>
            </div>

            {scanError ? (
              <Alert kind={kinds.DANGER}>
                {translate('SetupWizardScanError')}
              </Alert>
            ) : null}

            {importError ? (
              <Alert kind={kinds.DANGER}>
                {translate('SetupWizardImportError')}
              </Alert>
            ) : null}

            {scanResult ? (
              <div style={{ marginTop: 12 }}>
                <Alert kind={kinds.INFO}>
                  {translate('SetupWizardScanSummary', {
                    verifiedCount: scanResult.verifiedCount,
                    platformCount: scanResult.platforms.length,
                    duplicateCount: scanResult.duplicateCount,
                    unverifiedCount: scanResult.unverifiedCount,
                  })}
                </Alert>

                {scanResult.verifiedCount > 0 ? (
                  <div className={styles.inlineRow} style={{ marginTop: 10 }}>
                    <div style={{ minWidth: 190 }}>
                      <FormInput
                        type={inputTypes.SELECT}
                        name="importMode"
                        value={importMode}
                        isDisabled={isImporting}
                        values={[
                          { key: 'Move', value: translate('MoveToLibrary') },
                          { key: 'Copy', value: translate('CopyToLibrary') },
                          {
                            key: 'AdoptInPlace',
                            value: translate('AdoptInPlace'),
                          },
                        ]}
                        onChange={handleImportModeChange}
                      />
                    </div>

                    <SpinnerButton
                      kind={kinds.PRIMARY}
                      isSpinning={isImporting}
                      isDisabled={
                        isImporting ||
                        (importMode !== 'AdoptInPlace' && !effectiveRootPath)
                      }
                      onPress={handleSmartImportPress}
                    >
                      {translate('SetupWizardImportVerifiedRoms', {
                        count: scanResult.verifiedCount,
                      })}
                    </SpinnerButton>
                  </div>
                ) : null}
              </div>
            ) : null}

            {importResult ? (
              <div style={{ marginTop: 12 }}>
                <Alert kind={kinds.SUCCESS}>
                  {translate('SetupWizardImportSummary', {
                    importedCount: importResult.importedCount,
                    platformCount: importResult.platformsProvisionedCount,
                  })}
                </Alert>
              </div>
            ) : null}
          </div>
        ) : null}

        {step === 6 ? (
          <div>
            <p className={styles.stepIntro}>
              Setup is complete. Review your configuration below before adding
              your first console platform or configuring additional indexers.
            </p>

            <div className={styles.summaryList}>
              <div className={styles.summaryRow}>
                <span>Security &amp; Access</span>
                <span className={styles.summaryStatusConfigured}>
                  {authenticationEnabled ? 'Configured' : 'Disabled'}
                </span>
              </div>
              <div className={styles.summaryRow}>
                <span>Base Library Path</span>
                <span
                  className={
                    rootFolders.length > 0
                      ? styles.summaryStatusConfigured
                      : styles.summaryStatusSkipped
                  }
                >
                  {rootFolders.length > 0
                    ? rootFolders[0].path
                    : 'Not added yet'}
                </span>
              </div>
              <div className={styles.summaryRow}>
                <span>Rename Imported ROMs</span>
                <span className={styles.summaryStatusConfigured}>
                  {renameGamesValue ? 'Enabled' : 'Disabled'}
                </span>
              </div>
              <div className={styles.summaryRow}>
                <span>Internet Archive S3 Keys</span>
                <span
                  className={
                    hasIaKeys
                      ? styles.summaryStatusConfigured
                      : styles.summaryStatusSkipped
                  }
                >
                  {hasIaKeys ? 'Configured' : 'Anonymous (Optional)'}
                </span>
              </div>
              <div className={styles.summaryRow}>
                <span>Preferred Archives</span>
                <span className={styles.summaryStatusConfigured}>
                  {preferredArchives.length > 0
                    ? `${preferredArchives.length} archive(s)`
                    : 'Broad Search'}
                </span>
              </div>
              <div className={styles.summaryRow}>
                <span>Metadata Scrapers</span>
                <span className={styles.summaryStatusConfigured}>
                  {hasOptionalMetadata
                    ? 'MiSTer + Libretro + API Accounts'
                    : 'MiSTer + Libretro (Keyless)'}
                </span>
              </div>
            </div>

            <Alert kind={kinds.INFO}>
              {translate('SetupWizardOptionalSettingsNote')}
            </Alert>

            <div className={styles.quickActionCard}>
              <div className={styles.quickActionInfo}>
                <div className={styles.quickActionTitle}>
                  Indexers, Usenet, BitTorrent &amp; Prowlarr Sync
                </div>
                <div className={styles.quickActionDescription}>
                  Configure additional Usenet, BitTorrent, or Prowlarr sources
                  anytime under Settings → Indexers.
                </div>
              </div>
              <Button kind={kinds.DEFAULT} onPress={handleFinishIndexers}>
                Configure Indexers / Prowlarr Sync
              </Button>
            </div>
          </div>
        ) : null}
      </ModalBody>

      <ModalFooter>
        <div className={styles.footer}>
          <div>
            {step > 0 ? (
              <Button kind={kinds.DEFAULT} onPress={handleBack}>
                {translate('Back')}
              </Button>
            ) : null}
          </div>

          <div className={styles.footerActions}>
            {step > 0 && step < STEPS.length - 1 ? (
              <Button kind={kinds.DEFAULT} onPress={handleSkip}>
                {translate('Skip')}
              </Button>
            ) : null}

            {step < STEPS.length - 1 ? (
              <SpinnerErrorButton
                kind={kinds.PRIMARY}
                isSpinning={
                  isSavingGeneral ||
                  isAddingRootFolder ||
                  isSavingNaming ||
                  isSavingIaIndexer ||
                  isSavingMetadata
                }
                isDisabled={step === 0 && !authenticationEnabled}
                error={generalSaveError}
                onPress={handleNext}
              >
                {step === 0 && !hasGeneralPendingChanges && serverAuthEnabled
                  ? translate('Next')
                  : translate('SaveAndNext')}
              </SpinnerErrorButton>
            ) : (
              <>
                <Button kind={kinds.DEFAULT} onPress={handleFinishPlatforms}>
                  {translate('SetupWizardFinishDashboard')}
                </Button>
                <Button kind={kinds.PRIMARY} onPress={handleFinishAdd}>
                  {translate('SetupWizardFinishAddPlatform')}
                </Button>
              </>
            )}
          </div>
        </div>
      </ModalFooter>
    </ModalContent>
  );
}

export default SetupWizardModalContent;
