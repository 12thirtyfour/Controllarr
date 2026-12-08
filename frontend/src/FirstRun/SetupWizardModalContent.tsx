import classNames from 'classnames';
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import Alert from 'Components/Alert';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PathInput from 'Components/Form/PathInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import SpinnerButton from 'Components/Link/SpinnerButton';
import SpinnerErrorButton from 'Components/Link/SpinnerErrorButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import usePrevious from 'Helpers/Hooks/usePrevious';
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
  useIndexerSchema,
  useIndexers,
  useTestIndexer,
} from 'Settings/Indexers/useIndexers';
import { useSaveUiSettings } from 'Settings/UI/useUiSettings';
import { useSaveProviderSettings } from 'Settings/useProviderSettings';
import useSystemStatus from 'System/Status/useSystemStatus';
import { InputChanged } from 'typings/inputs';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import styles from './SetupWizardModal.module.css';

interface MetadataSourceConfigModel {
  enableNoIntroLibretro: boolean;
  enableHtgdbSmdb: boolean;
  enableIgdb: boolean;
  igdbClientId: string;
  igdbClientSecret: string;
  enableScreenScraper: boolean;
  screenScraperUsername: string;
  screenScraperPassword: string;
  enableTheGamesDb: boolean;
  theGamesDbApiKey: string;
  enableLaunchBox: boolean;
}

interface SetupWizardModalContentProps {
  isFirstRun?: boolean;
  onModalClose: () => void;
}

const STEPS = [
  { id: 'security', title: 'Security & Access' },
  { id: 'library', title: 'Base Library Path' },
  { id: 'ia-keys', title: 'Internet Archive Keys' },
  { id: 'preferred-archives', title: 'Preferred Archives' },
  { id: 'metadata', title: 'Metadata Scrapers' },
  { id: 'summary', title: 'Summary' },
] as const;

function getFieldValue(indexer: IndexerModel | undefined, name: string): unknown {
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

export default function SetupWizardModalContent({
  isFirstRun = false,
  onModalClose,
}: SetupWizardModalContentProps) {
  const navigate = useNavigate();
  const [step, setStep] = useState(0);

  // Step 1: Security & Access
  const { data: systemStatus, refetch: refetchStatus } = useSystemStatus();
  const {
    settings,
    isFetched: isGeneralFetched,
    error: generalError,
    isSaving: isSavingGeneral,
    saveError: generalSaveError,
    hasPendingChanges: hasGeneralPendingChanges,
    saveSettings: saveGeneralSettings,
    updateSetting: updateGeneralSetting,
  } = useManageGeneralSettings();

  const wasSavingGeneral = usePrevious(isSavingGeneral);
  const advanceAfterGeneralSaveRef = useRef(false);

  const {
    authenticationMethod,
    authenticationRequired,
    username,
    password,
    passwordConfirmation,
    allowedHosts,
    oidcAuthority,
    oidcClientId,
    oidcClientSecret,
    oidcUserIdentifier,
    oidcScopes,
  } = settings;

  const authenticationEnabled =
    authenticationMethod && authenticationMethod.value !== 'none';
  const serverAuthEnabled = systemStatus.authentication !== 'none';

  useEffect(() => {
    if (isSavingGeneral || !wasSavingGeneral || generalSaveError) {
      return;
    }

    refetchStatus();

    if (advanceAfterGeneralSaveRef.current) {
      advanceAfterGeneralSaveRef.current = false;
      setStep(1);
    }
  }, [isSavingGeneral, wasSavingGeneral, generalSaveError, refetchStatus]);

  const onSecurityInputChange = useCallback(
    (change: InputChanged) => {
      // @ts-expect-error input change events aren't typed
      updateGeneralSetting(change.name, change.value);
    },
    [updateGeneralSetting]
  );

  // Step 2: Base Library Path
  const { data: rootFolders } = useRootFolders();
  const { addRootFolder, isAdding: isAddingRootFolder, addError: addRootFolderError } =
    useAddRootFolder();
  const [newRootPath, setNewRootPath] = useState('');
  const wasAddingRootFolder = usePrevious(isAddingRootFolder);
  const advanceAfterRootFolderRef = useRef(false);

  useEffect(() => {
    if (isAddingRootFolder || !wasAddingRootFolder || addRootFolderError) {
      return;
    }

    setNewRootPath('');

    if (advanceAfterRootFolderRef.current) {
      advanceAfterRootFolderRef.current = false;
      setStep(2);
    }
  }, [isAddingRootFolder, wasAddingRootFolder, addRootFolderError]);

  const handleRootPathChange = useCallback((change: InputChanged<string>) => {
    setNewRootPath(change.value ?? '');
  }, []);

  const handleAddRootFolder = useCallback(() => {
    const trimmed = newRootPath.trim();

    if (!trimmed) {
      return;
    }

    addRootFolder({ path: trimmed });
  }, [newRootPath, addRootFolder]);

  // Step 3 & 4: Internet Archive Indexer (S3 Keys + Preferred Archives)
  const { data: indexers } = useIndexers();
  const { schema: indexerSchemas } = useIndexerSchema(true);

  const iaIndexer = useMemo(
    () =>
      indexers.find(
        (idx) =>
          idx.implementation?.toLowerCase() === 'internetarchiveindexer' ||
          idx.configContract?.toLowerCase() === 'internetarchiveindexersettings'
      ),
    [indexers]
  );

  const iaIndexerSchema = useMemo(
    () =>
      indexerSchemas.find(
        (idx) =>
          idx.implementation?.toLowerCase() === 'internetarchiveindexer' ||
          idx.configContract?.toLowerCase() === 'internetarchiveindexersettings'
      ),
    [indexerSchemas]
  );

  const activeIaTemplate = iaIndexer ?? iaIndexerSchema;

  const [s3AccessKey, setS3AccessKey] = useState('');
  const [s3SecretKey, setS3SecretKey] = useState('');
  const [preferredArchives, setPreferredArchives] = useState<string[]>([]);
  const [archiveUrlInput, setArchiveUrlInput] = useState('');
  const [iaTestMessage, setIaTestMessage] = useState<string | null>(null);
  const iaInitializedRef = useRef(false);

  useEffect(() => {
    if (iaInitializedRef.current || !activeIaTemplate) {
      return;
    }

    iaInitializedRef.current = true;
    setS3AccessKey(String(getFieldValue(activeIaTemplate, 's3AccessKey') ?? ''));
    setS3SecretKey(String(getFieldValue(activeIaTemplate, 's3SecretKey') ?? ''));
    setPreferredArchives(
      parseArchiveUrls(getFieldValue(activeIaTemplate, 'primaryArchiveUrls'))
    );
  }, [activeIaTemplate]);

  const {
    save: saveIaIndexer,
    isSaving: isSavingIaIndexer,
    saveError: iaSaveError,
  } = useSaveProviderSettings<IndexerModel>(
    iaIndexer?.id ?? 0,
    '/indexer',
    () => {
      setStep((prev) => Math.min(prev + 1, STEPS.length - 1));
    }
  );

  const {
    testIndexer,
    isTesting: isTestingIa,
    testError: iaTestError,
  } = useTestIndexer(
    () => {
      setIaTestMessage('Internet Archive connection succeeded.');
    },
    () => {
      setIaTestMessage(null);
    }
  );

  const buildUpdatedIaIndexer = useCallback((): IndexerModel | null => {
    if (!activeIaTemplate) {
      return null;
    }

    const baseIndexer: IndexerModel = iaIndexer
      ? { ...iaIndexer }
      : {
          ...activeIaTemplate,
          name: activeIaTemplate.name || 'Internet Archive',
          enableRss: activeIaTemplate.supportsRss,
          enableAutomaticSearch: activeIaTemplate.supportsSearch,
          enableInteractiveSearch: activeIaTemplate.supportsSearch,
        };

    return applyIndexerFields(baseIndexer, {
      s3AccessKey: s3AccessKey.trim(),
      s3SecretKey: s3SecretKey.trim(),
      primaryArchiveUrls: preferredArchives,
    });
  }, [activeIaTemplate, iaIndexer, s3AccessKey, s3SecretKey, preferredArchives]);

  const handleTestIaConnection = useCallback(() => {
    const payload = buildUpdatedIaIndexer();

    if (!payload) {
      return;
    }

    setIaTestMessage(null);
    testIndexer(payload);
  }, [buildUpdatedIaIndexer, testIndexer]);

  const handleAddArchiveUrl = useCallback(() => {
    const trimmed = archiveUrlInput.trim();

    if (!trimmed) {
      return;
    }

    setPreferredArchives((prev) =>
      prev.includes(trimmed) ? prev : [...prev, trimmed]
    );
    setArchiveUrlInput('');
  }, [archiveUrlInput]);

  const handleRemoveArchiveUrl = useCallback((urlToRemove: string) => {
    setPreferredArchives((prev) => prev.filter((url) => url !== urlToRemove));
  }, []);

  // Step 5: Optional Metadata Scrapers (No RetroAchievements)
  const { data: metadataSources } = useApiQuery<MetadataSourceConfigModel>({
    path: '/gamemetadata/sources',
  });

  const [screenScraperUsername, setScreenScraperUsername] = useState('');
  const [screenScraperPassword, setScreenScraperPassword] = useState('');
  const [igdbClientId, setIgdbClientId] = useState('');
  const [igdbClientSecret, setIgdbClientSecret] = useState('');
  const [theGamesDbApiKey, setTheGamesDbApiKey] = useState('');
  const metadataInitializedRef = useRef(false);

  useEffect(() => {
    if (metadataInitializedRef.current || !metadataSources) {
      return;
    }

    metadataInitializedRef.current = true;
    setScreenScraperUsername(metadataSources.screenScraperUsername ?? '');
    setScreenScraperPassword(metadataSources.screenScraperPassword ?? '');
    setIgdbClientId(metadataSources.igdbClientId ?? '');
    setIgdbClientSecret(metadataSources.igdbClientSecret ?? '');
    setTheGamesDbApiKey(metadataSources.theGamesDbApiKey ?? '');
  }, [metadataSources]);

  const {
    mutate: saveMetadataSources,
    isPending: isSavingMetadata,
    error: metadataSaveError,
  } = useApiMutation<MetadataSourceConfigModel, MetadataSourceConfigModel>({
    path: '/gamemetadata/sources',
    method: 'POST',
    mutationOptions: {
      onSuccess: () => {
        setStep(5);
      },
    },
  });

  // Step 6: Finish & persist setupWizardCompleted
  const saveUiSettings = useSaveUiSettings();

  const handleFinish = useCallback(
    (destination: 'add' | 'platforms') => {
      saveUiSettings({ setupWizardCompleted: true });
      onModalClose();

      if (destination === 'add') {
        navigate('/add/new');
      } else if (isFirstRun) {
        navigate('/platforms');
      }
    },
    [saveUiSettings, onModalClose, navigate, isFirstRun]
  );

  // Step navigation actions
  const handleBack = useCallback(() => {
    setStep((prev) => Math.max(0, prev - 1));
  }, []);

  const handleSkip = useCallback(() => {
    if (step === 0) {
      return;
    }

    setStep((prev) => Math.min(prev + 1, STEPS.length - 1));
  }, [step]);

  const handleNext = useCallback(() => {
    if (step === 0) {
      if (!authenticationEnabled) {
        return;
      }

      if (hasGeneralPendingChanges || !serverAuthEnabled) {
        advanceAfterGeneralSaveRef.current = true;
        saveGeneralSettings();
      } else {
        setStep(1);
      }

      return;
    }

    if (step === 1) {
      const trimmed = newRootPath.trim();

      if (trimmed) {
        advanceAfterRootFolderRef.current = true;
        addRootFolder({ path: trimmed });
      } else {
        setStep(2);
      }

      return;
    }

    if (step === 2 || step === 3) {
      const payload = buildUpdatedIaIndexer();

      if (payload) {
        saveIaIndexer(payload, { skipTesting: true, skipValidation: 'all' });
      } else {
        setStep((prev) => Math.min(prev + 1, STEPS.length - 1));
      }

      return;
    }

    if (step === 4) {
      const hasScreenScraper =
        screenScraperUsername.trim().length > 0 &&
        screenScraperPassword.trim().length > 0;
      const hasIgdb =
        igdbClientId.trim().length > 0 && igdbClientSecret.trim().length > 0;
      const hasTheGamesDb = theGamesDbApiKey.trim().length > 0;

      saveMetadataSources({
        enableNoIntroLibretro: metadataSources?.enableNoIntroLibretro ?? true,
        enableHtgdbSmdb: metadataSources?.enableHtgdbSmdb ?? true,
        enableLaunchBox: metadataSources?.enableLaunchBox ?? true,
        enableScreenScraper:
          hasScreenScraper || Boolean(metadataSources?.enableScreenScraper),
        screenScraperUsername: screenScraperUsername.trim(),
        screenScraperPassword: screenScraperPassword.trim(),
        enableIgdb: hasIgdb || Boolean(metadataSources?.enableIgdb),
        igdbClientId: igdbClientId.trim(),
        igdbClientSecret: igdbClientSecret.trim(),
        enableTheGamesDb:
          hasTheGamesDb || Boolean(metadataSources?.enableTheGamesDb),
        theGamesDbApiKey: theGamesDbApiKey.trim(),
      });
    }
  }, [
    step,
    authenticationEnabled,
    hasGeneralPendingChanges,
    serverAuthEnabled,
    saveGeneralSettings,
    newRootPath,
    addRootFolder,
    buildUpdatedIaIndexer,
    saveIaIndexer,
    screenScraperUsername,
    screenScraperPassword,
    igdbClientId,
    igdbClientSecret,
    theGamesDbApiKey,
    metadataSources,
    saveMetadataSources,
  ]);

  const canCloseModal = !isFirstRun || serverAuthEnabled;

  const hasIaKeys =
    s3AccessKey.trim().length > 0 && s3SecretKey.trim().length > 0;
  const hasAnyScraper =
    (screenScraperUsername.trim().length > 0 &&
      screenScraperPassword.trim().length > 0) ||
    (igdbClientId.trim().length > 0 && igdbClientSecret.trim().length > 0) ||
    theGamesDbApiKey.trim().length > 0;

  return (
    <ModalContent showCloseButton={canCloseModal} onModalClose={onModalClose}>
      <ModalHeader>
        Controllarr Setup Wizard — Step {step + 1} of {STEPS.length}:{' '}
        {STEPS[step].title}
      </ModalHeader>

      <ModalBody>
        <div className={styles.stepper} aria-label="Setup wizard steps">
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
                {index < step ? <Icon name={icons.CHECK} size={11} /> : index + 1}
              </span>
              <span>{item.title}</span>
            </div>
          ))}
        </div>

        {step === 0 ? (
          <div>
            <Alert kind={isFirstRun && !serverAuthEnabled ? kinds.WARNING : kinds.INFO}>
              {isFirstRun && !serverAuthEnabled
                ? 'Welcome to Controllarr! This wizard will walk you through securing your instance, choosing your base library path, connecting Internet Archive, and setting up optional metadata scrapers. Authentication is required before continuing.'
                : 'Review or update your login method, credentials, and allowed hosts before continuing.'}
            </Alert>

            {isGeneralFetched && !generalError ? (
              <div>
                <FormRow>
                  <FormLabel>{translate('AuthenticationMethod')}</FormLabel>
                  <FormInputHelpText
                    text={translate('AuthenticationMethodHelpText')}
                  />
                  <FormInputHelpText
                    text={
                      authenticationMethod?.value === 'none'
                        ? translate('AuthenticationMethodHelpTextWarning')
                        : undefined
                    }
                    isWarning={true}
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

                <FormRow>
                  <FormLabel>{translate('AllowedHosts')}</FormLabel>
                  <FormInputHelpText
                    text={translate('AllowedHostsHelpText')}
                    link="https://github.com/12thirtyfour/Controllarr/wiki/Settings#host"
                  />
                  <FormInputHelpText
                    text={translate('RestartRequiredHelpTextWarning')}
                    isWarning={true}
                  />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="allowedHosts"
                    onChange={onSecurityInputChange}
                    {...allowedHosts}
                  />
                </FormRow>
              </div>
            ) : (
              <LoadingIndicator />
            )}
          </div>
        ) : null}

        {step === 1 ? (
          <div>
            <p className={styles.stepIntro}>
              Choose the base root folder where your ROM library lives (for
              example, <code>/roms</code> or <code>D:\ROMs</code>). Controllarr
              automatically organizes individual console platforms into
              subfolders beneath this path. You can add additional root folders
              anytime in <strong>Settings → Media Management</strong>.
            </p>

            <div className={styles.fieldGroup}>
              <FormLabel>Base Library Folder</FormLabel>
              <div className={styles.inlineRow}>
                <div className={styles.inlineGrow}>
                  <PathInput
                    name="wizardRootPath"
                    value={newRootPath}
                    placeholder="/roms"
                    includeFiles={false}
                    onChange={handleRootPathChange}
                  />
                </div>
                <SpinnerButton
                  kind={kinds.DEFAULT}
                  isSpinning={isAddingRootFolder}
                  isDisabled={!newRootPath.trim()}
                  onPress={handleAddRootFolder}
                >
                  Add Folder
                </SpinnerButton>
              </div>
            </div>

            {addRootFolderError ? (
              <Alert kind={kinds.DANGER}>
                {addRootFolderError.statusBody &&
                Array.isArray(addRootFolderError.statusBody) &&
                addRootFolderError.statusBody[0]?.errorMessage
                  ? addRootFolderError.statusBody[0].errorMessage
                  : 'Unable to add the selected library folder.'}
              </Alert>
            ) : null}

            {rootFolders.length > 0 ? (
              <div className={styles.list}>
                {rootFolders.map((folder) => (
                  <div key={folder.id} className={styles.listItem}>
                    <span>{folder.path}</span>
                    <span className={styles.listItemMeta}>
                      {typeof folder.freeSpace === 'number'
                        ? `${formatBytes(folder.freeSpace)} free`
                        : folder.accessible
                          ? 'Accessible'
                          : 'Unavailable'}
                    </span>
                  </div>
                ))}
              </div>
            ) : (
              <Alert kind={kinds.INFO}>
                No root library folder configured yet. Enter or browse to a
                folder above, or skip to set it up later.
              </Alert>
            )}
          </div>
        ) : null}

        {step === 2 ? (
          <div>
            <Alert kind={kinds.INFO}>
              <strong>Internet Archive</strong> is Controllarr&apos;s primary
              acquisition backbone. S3 API keys are <strong>not required</strong>{' '}
              — anonymous searches and downloads work out of the box —{' '}
              <strong>
                but creating a free account and adding your S3 keys will yield
                better results
              </strong>{' '}
              (unlocks login-gated archives, reduces rate limiting, and improves
              download reliability).
            </Alert>

            <p className={styles.stepIntro}>
              1. Create or sign in to a free{' '}
              <Link to="https://archive.org/account/signup">
                Internet Archive account
              </Link>
              .<br />
              2. Retrieve your S3 Access Key &amp; Secret Key from the{' '}
              <Link to="https://archive.org/account/s3.php">
                Internet Archive S3 Keys page
              </Link>{' '}
              and paste them below.
            </p>

            <FormRow>
              <FormLabel>S3 Access Key</FormLabel>
              <FormInput
                type={inputTypes.TEXT}
                name="s3AccessKey"
                value={s3AccessKey}
                placeholder="Optional IA S3 access key"
                onChange={(change: InputChanged<string>) =>
                  setS3AccessKey(change.value ?? '')
                }
              />
            </FormRow>

            <FormRow>
              <FormLabel>S3 Secret Key</FormLabel>
              <FormInput
                type={inputTypes.PASSWORD}
                name="s3SecretKey"
                value={s3SecretKey}
                placeholder="Optional IA S3 secret key"
                onChange={(change: InputChanged<string>) =>
                  setS3SecretKey(change.value ?? '')
                }
              />
            </FormRow>

            <div className={styles.inlineRow}>
              <SpinnerErrorButton
                kind={kinds.DEFAULT}
                isSpinning={isTestingIa}
                isDisabled={!activeIaTemplate}
                error={iaTestError}
                onPress={handleTestIaConnection}
              >
                Test Connection
              </SpinnerErrorButton>
              {iaTestMessage ? (
                <span className={styles.summaryStatusConfigured}>
                  {iaTestMessage}
                </span>
              ) : null}
            </div>

            {iaSaveError ? (
              <Alert kind={kinds.DANGER}>
                Failed to save Internet Archive S3 credentials.
              </Alert>
            ) : null}
          </div>
        ) : null}

        {step === 3 ? (
          <div>
            <Alert kind={kinds.INFO}>
              Preferred Archives are <strong>not required</strong> — Controllarr
              automatically searches Internet Archive broadly without any listed
              archives — <strong>but adding preferred archives will yield better, faster, and cleaner results</strong>.
              You can always add, remove, or reorder them later under{' '}
              <strong>Settings → Indexers → Internet Archive</strong>.
            </Alert>

            <p className={styles.stepIntro}>
              Paste an Internet Archive collection or item URL (for example:{' '}
              <code>https://archive.org/details/example-console-collection</code>
              ). Listed archives are checked in order before falling back to
              global search.
            </p>

            <div className={styles.fieldGroup}>
              <FormLabel>Add Preferred Archive URL</FormLabel>
              <div className={styles.inlineRow}>
                <div className={styles.inlineGrow}>
                  <FormInput
                    type={inputTypes.TEXT}
                    name="preferredArchiveInput"
                    value={archiveUrlInput}
                    placeholder="https://archive.org/details/example-console-collection"
                    onChange={(change: InputChanged<string>) =>
                      setArchiveUrlInput(change.value ?? '')
                    }
                  />
                </div>
                <Button
                  kind={kinds.DEFAULT}
                  isDisabled={!archiveUrlInput.trim()}
                  onPress={handleAddArchiveUrl}
                >
                  Add
                </Button>
              </div>
            </div>

            {preferredArchives.length > 0 ? (
              <div className={styles.list}>
                {preferredArchives.map((url, index) => (
                  <div key={url} className={styles.listItem}>
                    <span>
                      <strong>#{index + 1}</strong> {url}
                    </span>
                    <IconButton
                      name={icons.DELETE}
                      title="Remove archive"
                      onPress={() => handleRemoveArchiveUrl(url)}
                    />
                  </div>
                ))}
              </div>
            ) : (
              <Alert kind={kinds.INFO}>
                No preferred archives listed. Controllarr will search Internet
                Archive directly, and you can add curated collections later in
                Indexer settings.
              </Alert>
            )}

            {iaSaveError ? (
              <Alert kind={kinds.DANGER}>
                Failed to save preferred archive URLs.
              </Alert>
            ) : null}
          </div>
        ) : null}

        {step === 4 ? (
          <div>
            <Alert kind={kinds.INFO}>
              Built-in <strong>No-Intro / Libretro</strong> and{' '}
              <strong>LaunchBox</strong> metadata sources work automatically
              with no accounts required. Add optional credentials below if you
              want richer artwork, screenshots, or descriptions.
            </Alert>

            <div className={styles.scraperCard}>
              <div className={styles.scraperHeader}>
                <span>ScreenScraper</span>
                <span className={styles.scraperDescription}>
                  Box art, screenshots, clear logos &amp; video previews
                </span>
              </div>
              <div className={styles.scraperGrid}>
                <FormInput
                  type={inputTypes.TEXT}
                  name="screenScraperUsername"
                  value={screenScraperUsername}
                  placeholder="ScreenScraper Username (optional)"
                  onChange={(change: InputChanged<string>) =>
                    setScreenScraperUsername(change.value ?? '')
                  }
                />
                <FormInput
                  type={inputTypes.PASSWORD}
                  name="screenScraperPassword"
                  value={screenScraperPassword}
                  placeholder="ScreenScraper Password (optional)"
                  onChange={(change: InputChanged<string>) =>
                    setScreenScraperPassword(change.value ?? '')
                  }
                />
              </div>
            </div>

            <div className={styles.scraperCard}>
              <div className={styles.scraperHeader}>
                <span>IGDB</span>
                <span className={styles.scraperDescription}>
                  Rich game descriptions, genres &amp; release metadata
                </span>
              </div>
              <div className={styles.scraperGrid}>
                <FormInput
                  type={inputTypes.TEXT}
                  name="igdbClientId"
                  value={igdbClientId}
                  placeholder="IGDB / Twitch Client ID (optional)"
                  onChange={(change: InputChanged<string>) =>
                    setIgdbClientId(change.value ?? '')
                  }
                />
                <FormInput
                  type={inputTypes.PASSWORD}
                  name="igdbClientSecret"
                  value={igdbClientSecret}
                  placeholder="IGDB / Twitch Client Secret (optional)"
                  onChange={(change: InputChanged<string>) =>
                    setIgdbClientSecret(change.value ?? '')
                  }
                />
              </div>
            </div>

            <div className={styles.scraperCard}>
              <div className={styles.scraperHeader}>
                <span>TheGamesDB</span>
                <span className={styles.scraperDescription}>
                  Fallback box art &amp; game metadata
                </span>
              </div>
              <FormInput
                type={inputTypes.PASSWORD}
                name="theGamesDbApiKey"
                value={theGamesDbApiKey}
                placeholder="TheGamesDB API Key (optional)"
                onChange={(change: InputChanged<string>) =>
                  setTheGamesDbApiKey(change.value ?? '')
                }
              />
            </div>

            {metadataSaveError ? (
              <Alert kind={kinds.DANGER}>
                Failed to save metadata scraper settings.
              </Alert>
            ) : null}
          </div>
        ) : null}

        {step === 5 ? (
          <div>
            <p className={styles.stepIntro}>
              Setup is complete. Review your configuration below before adding
              your first console platform.
            </p>

            <div className={styles.summaryList}>
              <div className={styles.summaryRow}>
                <span>Security &amp; Access</span>
                <span className={styles.summaryStatusConfigured}>
                  {authenticationMethod?.value && authenticationMethod.value !== 'none'
                    ? `Configured (${authenticationMethod.value})`
                    : 'Configured'}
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
                    ? `${rootFolders.length} folder(s) (${rootFolders[0].path})`
                    : 'Skipped (add in Media Management)'}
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
                  {hasIaKeys ? 'Configured' : 'Anonymous mode (optional)'}
                </span>
              </div>

              <div className={styles.summaryRow}>
                <span>Preferred Archives</span>
                <span
                  className={
                    preferredArchives.length > 0
                      ? styles.summaryStatusConfigured
                      : styles.summaryStatusSkipped
                  }
                >
                  {preferredArchives.length > 0
                    ? `${preferredArchives.length} archive(s)`
                    : 'None (global search)'}
                </span>
              </div>

              <div className={styles.summaryRow}>
                <span>Optional Metadata Scrapers</span>
                <span
                  className={
                    hasAnyScraper
                      ? styles.summaryStatusConfigured
                      : styles.summaryStatusSkipped
                  }
                >
                  {hasAnyScraper ? 'Configured' : 'Built-in defaults only'}
                </span>
              </div>
            </div>

            <Alert kind={kinds.INFO}>
              Need <strong>Mega</strong>, <strong>Usenet</strong>{' '}
              (SABnzbd/NZBGet/Newznab), or <strong>BitTorrent</strong>{' '}
              (qBittorrent/Transmission/Torznab)? You can add them anytime under{' '}
              <strong>Settings → Download Clients</strong> and{' '}
              <strong>Settings → Indexers</strong>.
            </Alert>
          </div>
        ) : null}
      </ModalBody>

      <ModalFooter>
        <div className={styles.footer}>
          <div>
            {step > 0 ? (
              <Button kind={kinds.DEFAULT} onPress={handleBack}>
                Back
              </Button>
            ) : null}
          </div>

          <div className={styles.footerActions}>
            {step > 0 && step < STEPS.length - 1 ? (
              <Button kind={kinds.DEFAULT} onPress={handleSkip}>
                Skip
              </Button>
            ) : null}

            {step < STEPS.length - 1 ? (
              <SpinnerErrorButton
                kind={kinds.PRIMARY}
                isSpinning={
                  isSavingGeneral ||
                  isAddingRootFolder ||
                  isSavingIaIndexer ||
                  isSavingMetadata
                }
                isDisabled={step === 0 && !authenticationEnabled}
                error={generalSaveError}
                onPress={handleNext}
              >
                {step === 0 && !hasGeneralPendingChanges && serverAuthEnabled
                  ? 'Next'
                  : 'Save & Next'}
              </SpinnerErrorButton>
            ) : (
              <>
                <Button
                  kind={kinds.DEFAULT}
                  onPress={() => handleFinish('platforms')}
                >
                  Finish &amp; Go to Dashboard
                </Button>
                <Button
                  kind={kinds.PRIMARY}
                  onPress={() => handleFinish('add')}
                >
                  Finish &amp; Add Your First Platform
                </Button>
              </>
            )}
          </div>
        </div>
      </ModalFooter>
    </ModalContent>
  );
}
