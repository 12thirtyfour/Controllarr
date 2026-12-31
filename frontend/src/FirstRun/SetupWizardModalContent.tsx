import classNames from 'classnames';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import Alert from 'Components/Alert';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import PathInput from 'Components/Form/PathInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import SpinnerErrorButton from 'Components/Link/SpinnerErrorButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import { icons, inputTypes, kinds } from 'Helpers/Props';
import useRootFolders, { useAddRootFolder } from 'RootFolder/useRootFolders';
import AuthenticationMethodSettings from 'Settings/General/AuthenticationMethodSettings';
import {
  authenticationMethodOptions,
  authenticationRequiredOptions,
} from 'Settings/General/SecuritySettings';
import { useManageGeneralSettings } from 'Settings/General/useGeneralSettings';
import {
  useSaveUiSettings,
  useUiSettingsValues,
} from 'Settings/UI/useUiSettings';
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
  { id: 'security', titleKey: 'SetupWizardStepSecurity' },
  { id: 'library', titleKey: 'SetupWizardStepLibrary' },
  { id: 'smart-import', titleKey: 'SetupWizardStepSmartImport' },
] as const;

const CONSOLE_REGION_OPTIONS = [
  { key: 'US', value: 'North America / USA (NES, Genesis, TurboGrafx-16)' },
  { key: 'EU', value: 'Europe / PAL (NES, Mega Drive, TurboGrafx)' },
  { key: 'JP', value: 'Japan / NTSC-J (Famicom, Mega Drive, PC Engine)' },
];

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

  const { data: rootFolders = [] } = useRootFolders();
  const {
    addRootFolderAsync,
    isAdding: isAddingRootFolder,
    addError: addRootFolderError,
  } = useAddRootFolder();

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
      mode: string;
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

  useEffect(() => {
    if (!newRootFolderPath && rootFolders.length > 0) {
      setNewRootFolderPath(rootFolders[0].path);
    }
  }, [newRootFolderPath, rootFolders]);

  const effectiveRootPath = useMemo(() => {
    return rootFolders[0]?.path ?? newRootFolderPath.trim();
  }, [rootFolders, newRootFolderPath]);

  const onSecurityInputChange = useCallback(
    ({ name, value }: InputChanged<unknown>) => {
      updateGeneralSetting(name as never, value as never);
    },
    [updateGeneralSetting]
  );

  const handleRootFolderChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setNewRootFolderPath(value);
    },
    []
  );

  const handleImportFolderChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setImportFolderPath(value);
      setScanResult(null);
      setImportResult(null);
    },
    []
  );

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
      return true;
    } catch {
      return false;
    }
  }, [addRootFolderAsync, newRootFolderPath, rootFolders]);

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

      if (ok) {
        setStep(2);
      }
    }
  }, [
    authenticationEnabled,
    handleAddRootFolder,
    hasGeneralPendingChanges,
    saveGeneralSettingsAsync,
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

  return (
    <ModalContent
      showCloseButton={!isFirstRun || serverAuthEnabled}
      onModalClose={onModalClose}
    >
      <ModalHeader>
        {translate('SetupWizardHeader', {
          step: step + 1,
          totalSteps: STEPS.length,
          title: translate(STEPS[step].titleKey),
        })}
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
              <span>{translate(item.titleKey)}</span>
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
          </div>
        ) : null}

        {step === 2 ? (
          <div>
            <p className={styles.stepIntro}>
              {translate('SetupWizardSmartImportIntro')}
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

            <div style={{ marginTop: 14 }}>
              <Alert kind={kinds.INFO}>
                {translate('SetupWizardOptionalSettingsNote')}
              </Alert>
            </div>

            <div className={styles.quickActionCard}>
              <div className={styles.quickActionInfo}>
                <div className={styles.quickActionTitle}>
                  Indexers, Internet Archive &amp; Prowlarr Sync
                </div>
                <div className={styles.quickActionDescription}>
                  Configure Usenet, BitTorrent, Internet Archive, or Prowlarr
                  sources to start searching for ROMs right away.
                </div>
              </div>
              <Button kind={kinds.DEFAULT} onPress={handleFinishIndexers}>
                Configure Indexers / Internet Archive / Prowlarr Sync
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
                isSpinning={isSavingGeneral || isAddingRootFolder}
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
