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
import { useSaveUiSettings } from 'Settings/UI/useUiSettings';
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
  { id: 'library', title: 'Base Library Path' },
  { id: 'smart-import', title: 'Smart ROM Import (Optional)' },
] as const;

function SetupWizardModalContent({
  isFirstRun = false,
  onModalClose,
}: SetupWizardModalContentProps) {
  const navigate = useNavigate();
  const [step, setStep] = useState(0);
  const saveUiSettings = useSaveUiSettings();
  const systemStatus = useSystemStatusData();

  const {
    settings: generalSettings,
    isFetched: isGeneralFetched,
    error: generalError,
    isSaving: isSavingGeneral,
    saveError: generalSaveError,
    hasPendingChanges: hasGeneralPendingChanges,
    saveSettings: saveGeneralSettings,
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
  const [importMode, setImportMode] = useState<'Move' | 'Copy' | 'AdoptInPlace'>('Move');
  const [scanResult, setScanResult] = useState<SmartImportScanResult | null>(null);
  const [importResult, setImportResult] = useState<SmartImportExecuteResult | null>(null);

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

  const authMethod = String(authenticationMethod?.value ?? 'none').toLowerCase();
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
        saveGeneralSettings();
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
    saveGeneralSettings,
    step,
  ]);

  const handleSkip = useCallback(() => {
    setStep((prev) => Math.min(prev + 1, STEPS.length - 1));
  }, []);

  const handleBack = useCallback(() => {
    setStep((prev) => Math.max(prev - 1, 0));
  }, []);

  const handleFinish = useCallback(
    (destination: 'add' | 'platforms') => {
      saveUiSettings({ setupWizardCompleted: true });
      onModalClose();
      if (destination === 'add') {
        navigate('/add/new');
      } else {
        navigate('/');
      }
    },
    [navigate, onModalClose, saveUiSettings]
  );

  return (
    <ModalContent showCloseButton={!isFirstRun || serverAuthEnabled} onModalClose={onModalClose}>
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
            <Alert kind={authenticationEnabled ? kinds.INFO : kinds.WARNING}>
              {isFirstRun && !serverAuthEnabled
                ? 'Choose an authentication method to protect your Controllarr instance before continuing.'
                : 'Review your authentication settings before continuing.'}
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
              Choose the base root folder where Controllarr will organize your
              verified console ROM library (for example, <code>/roms</code>).
            </p>

            {rootFolders.length > 0 ? (
              <div className={styles.list}>
                {rootFolders.map((rf) => (
                  <div key={rf.id} className={styles.listItem}>
                    <span>{rf.path}</span>
                    {typeof rf.freeSpace === 'number' ? (
                      <span className={styles.listItemMeta}>
                        {formatBytes(rf.freeSpace)} free
                      </span>
                    ) : null}
                  </div>
                ))}
              </div>
            ) : null}

            <div className={styles.fieldGroup}>
              <FormLabel>Root Folder Path</FormLabel>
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
                  Add Folder
                </SpinnerButton>
              </div>
            </div>

            {addRootFolderError ? (
              <Alert kind={kinds.DANGER}>Failed to add root folder.</Alert>
            ) : null}
          </div>
        ) : null}

        {step === 2 ? (
          <div>
            <p className={styles.stepIntro}>
              Optional: Point Controllarr at an existing ROM folder to scan
              hashes against the built-in DAT index and auto-import verified
              games across platforms. You can also do this anytime from{' '}
              <strong>Add Platform → Import</strong>.
            </p>

            <div className={styles.fieldGroup}>
              <FormLabel>Existing ROM Folder (Optional)</FormLabel>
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
                  onPress={() => runSmartScan({ folderPath: importFolderPath.trim() })}
                >
                  {isScanning ? 'Scanning...' : 'Scan Hashes'}
                </SpinnerButton>
              </div>
            </div>

            {scanError ? (
              <Alert kind={kinds.DANGER}>
                Unable to scan folder with the DAT hash index.
              </Alert>
            ) : null}

            {importError ? (
              <Alert kind={kinds.DANGER}>
                Unable to import scanned ROMs.
              </Alert>
            ) : null}

            {scanResult ? (
              <div style={{ marginTop: 12 }}>
                <Alert kind={kinds.INFO}>
                  Found <strong>{scanResult.verifiedCount}</strong> verified
                  ROM(s) across <strong>{scanResult.platforms.length}</strong>{' '}
                  platform(s) ({scanResult.duplicateCount} duplicate(s),{' '}
                  {scanResult.unverifiedCount} unverified skipped).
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
                          { key: 'Move', value: 'Move to Library' },
                          { key: 'Copy', value: 'Copy to Library' },
                          { key: 'AdoptInPlace', value: 'Adopt In-Place' },
                        ]}
                        onChange={({ value }: InputChanged<string>) =>
                          setImportMode(
                            (value as 'Move' | 'Copy' | 'AdoptInPlace') ||
                              'Move'
                          )
                        }
                      />
                    </div>

                    <SpinnerButton
                      kind={kinds.PRIMARY}
                      isSpinning={isImporting}
                      onPress={() =>
                        runSmartImport({
                          folderPath: importFolderPath.trim(),
                          rootFolderPath: effectiveRootPath,
                          mode: importMode,
                          autoAddMissingPlatforms: true,
                          scanId: scanResult?.scanId,
                        })
                      }
                    >
                      Import {scanResult.verifiedCount} Verified ROM(s)
                    </SpinnerButton>
                  </div>
                ) : null}
              </div>
            ) : null}

            {importResult ? (
              <div style={{ marginTop: 12 }}>
                <Alert kind={kinds.SUCCESS}>
                  Imported <strong>{importResult.importedCount}</strong> ROM(s)
                  into {importResult.platformsProvisionedCount} new platform(s).
                </Alert>
              </div>
            ) : null}

            <div style={{ marginTop: 14 }}>
              <Alert kind={kinds.INFO}>
                Optional indexers, Internet Archive keys, Usenet/BitTorrent
                clients, and metadata scrapers can be configured anytime under{' '}
                <strong>Settings</strong>.
              </Alert>
            </div>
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
                isSpinning={isSavingGeneral || isAddingRootFolder}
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

export default SetupWizardModalContent;
