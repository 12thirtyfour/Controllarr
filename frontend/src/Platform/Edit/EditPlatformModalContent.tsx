import React, { useCallback, useEffect, useMemo, useState } from 'react';
import CommandNames from 'Commands/CommandNames';
import { useExecuteCommand } from 'Commands/useCommands';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputButton from 'Components/Form/FormInputButton';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import SpinnerErrorButton from 'Components/Link/SpinnerErrorButton';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { usePendingChangesStore } from 'Helpers/Hooks/usePendingChangesStore';
import usePrevious from 'Helpers/Hooks/usePrevious';
import { icons, inputTypes, kinds, sizes } from 'Helpers/Props';
import MovePlatformModal from 'Platform/MovePlatform/MovePlatformModal';
import Series from 'Platform/Platform';
import SeriesMovePending from 'Platform/PlatformMovePending';
import { useSaveSeries, useSingleSeries } from 'Platform/usePlatform';
import { InputChanged } from 'typings/inputs';
import selectSettings from 'Utilities/selectSettings';
import translate from 'Utilities/String/translate';
import RootFolderModal from './RootFolder/RootFolderModal';
import { RootFolderUpdated } from './RootFolder/RootFolderModalContent';
import styles from './EditPlatformModalContent.module.css';

export interface EditPlatformModalContentProps {
  platformId: number;
  onModalClose: () => void;
  onDeletePlatformPress: () => void;
}

const COLLECTION_STRATEGY_OPTIONS = [
  { key: 'oneGameOneRom', value: '1G1R (Single Preferred Region)' },
  {
    key: 'oneGamePerRegionPerConsole',
    value: '1G1R Multi-Region (1 Per Monitored Region)',
  },
  {
    key: 'preservationist',
    value: 'Completionist (All Revisions, Regions & Variants)',
  },
];

const REVISION_PREFERENCE_OPTIONS = [
  {
    key: 'latestRevision',
    value: 'Newest / Latest Revision (Rev A, v1.1, v1.2)',
  },
  {
    key: 'initialRelease',
    value: 'Original Retail Release (Rev 0 / v1.0)',
  },
];

const ENCRYPTION_PREFERENCE_OPTIONS = [
  {
    key: 'notEncrypted',
    value: 'Decrypted',
  },
  {
    key: 'encrypted',
    value: 'Encrypted',
  },
];

function normalizeCollectionStrategy(val: unknown): string {
  if (val === 1 || val === '1' || val === 'preservationist') {
    return 'preservationist';
  }

  if (val === 2 || val === '2' || val === 'oneGamePerRegionPerConsole') {
    return 'oneGamePerRegionPerConsole';
  }

  return 'oneGameOneRom';
}

function normalizeRevisionPreference(val: unknown): string {
  if (val === 1 || val === '1' || val === 'initialRelease') {
    return 'initialRelease';
  }

  return 'latestRevision';
}

function normalizeEncryptionPreference(
  val: unknown,
  seasonTypeFallback?: string,
  preferEncryptedFallback?: boolean
): string {
  if (
    val === 1 ||
    val === '1' ||
    val === 'encrypted' ||
    seasonTypeFallback === 'encrypted' ||
    (val === undefined && preferEncryptedFallback)
  ) {
    return 'encrypted';
  }

  return 'notEncrypted';
}

function hasEncryptedAndDecryptedCollections(series: {
  catalogId?: number;
  titleSlug?: string;
}): boolean {
  const slug = (series.titleSlug ?? '').toLowerCase();
  return (
    series.catalogId === 1012 ||
    series.catalogId === 1013 ||
    slug === 'nds' ||
    slug === '3ds'
  );
}

function EditPlatformModalContent({
  platformId,
  onModalClose,
  onDeletePlatformPress,
}: EditPlatformModalContentProps) {
  const series = useSingleSeries(platformId)!;

  const {
    title,
    monitored,
    monitorNewItems,
    qualityProfileId,
    seriesType,
    seasonType,
    language,
    path,
    pendingPath,
    tags,
    rootFolderPath: initialRootFolderPath,
  } = series;

  const { pendingChanges, setPendingChange } = usePendingChangesStore<Series>(
    {}
  );

  const [isRootFolderModalOpen, setIsRootFolderModalOpen] = useState(false);
  const [rootFolderPath, setRootFolderPath] = useState(initialRootFolderPath);
  const isPathChanging = !!(
    pendingChanges.path && path !== pendingChanges.path
  );
  const [isConfirmMoveModalOpen, setIsConfirmMoveModalOpen] = useState(false);

  const { saveSeries, isSaving, saveError } = useSaveSeries(isPathChanging);
  const wasSaving = usePrevious(isSaving);
  const executeCommand = useExecuteCommand();

  const initialCompressionEnabled = useMemo(() => {
    const format = String(series.preferredArchiveFormat ?? '')
      .trim()
      .toLowerCase();
    return !(
      format === 'none' ||
      format === 'uncompressed' ||
      format === 'disabled' ||
      format === 'false'
    );
  }, [series.preferredArchiveFormat]);

  const currentCompressionEnabled = useMemo(() => {
    const raw =
      pendingChanges.preferredArchiveFormat ?? series.preferredArchiveFormat;
    const format = String(raw ?? '')
      .trim()
      .toLowerCase();
    return !(
      format === 'none' ||
      format === 'uncompressed' ||
      format === 'disabled' ||
      format === 'false'
    );
  }, [pendingChanges.preferredArchiveFormat, series.preferredArchiveFormat]);

  const isCompressionChanging =
    currentCompressionEnabled !== initialCompressionEnabled;
  const [convertExistingCompression, setConvertExistingCompression] =
    useState(false);

  const { settings, ...otherSettings } = useMemo(() => {
    return selectSettings(
      {
        monitored,
        monitorNewItems,
        qualityProfileId,
        seriesType,
        seasonType,
        language,
        path,
        tags,
        collectionStrategy: normalizeCollectionStrategy(
          series.collectionStrategy
        ),
        revisionPreference: normalizeRevisionPreference(
          series.revisionPreference
        ),
        encryptionPreference: normalizeEncryptionPreference(
          series.encryptionPreference,
          series.seasonType,
          Boolean(series.preferEncryptedRoms ?? series.useSceneNumbering)
        ),
        pinnedVersion: series.pinnedVersion ?? '',
        preferEncryptedRoms: Boolean(
          series.preferEncryptedRoms ?? series.useSceneNumbering
        ),
      },
      {
        ...pendingChanges,
        ...(pendingChanges.collectionStrategy === undefined
          ? {}
          : {
              collectionStrategy: normalizeCollectionStrategy(
                pendingChanges.collectionStrategy
              ) as unknown as number,
            }),
        ...(pendingChanges.revisionPreference === undefined
          ? {}
          : {
              revisionPreference: normalizeRevisionPreference(
                pendingChanges.revisionPreference
              ) as unknown as number,
            }),
        ...(pendingChanges.encryptionPreference === undefined
          ? {}
          : {
              encryptionPreference: normalizeEncryptionPreference(
                pendingChanges.encryptionPreference
              ) as unknown as number,
            }),
      },
      saveError
    );
  }, [
    monitored,
    monitorNewItems,
    qualityProfileId,
    seriesType,
    seasonType,
    language,
    path,
    tags,
    series.collectionStrategy,
    series.revisionPreference,
    series.encryptionPreference,
    series.seasonType,
    series.pinnedVersion,
    series.preferEncryptedRoms,
    series.useSceneNumbering,
    pendingChanges,
    saveError,
  ]);

  const handleInputChange = useCallback(
    ({ name, value }: InputChanged) => {
      if (name === 'encryptionPreference') {
        const normalized = normalizeEncryptionPreference(value);
        setPendingChange('encryptionPreference', normalized);
        setPendingChange('seasonType', normalized);
        setPendingChange('preferEncryptedRoms', normalized === 'encrypted');
        setPendingChange('useSceneNumbering', normalized === 'encrypted');
        return;
      }

      if (name === 'enableCompression') {
        const enabled = Boolean(value);
        setPendingChange('preferredArchiveFormat', enabled ? 'auto' : 'none');
        return;
      }

      // @ts-expect-error name needs to be keyof Series
      setPendingChange(name, value);
    },
    [setPendingChange]
  );

  const handleRootFolderPress = useCallback(() => {
    setIsRootFolderModalOpen(true);
  }, []);

  const handleConvertExistingCompressionChange = useCallback(
    ({ value }: InputChanged) => {
      setConvertExistingCompression(Boolean(value));
    },
    []
  );

  const handleRootFolderModalClose = useCallback(() => {
    setIsRootFolderModalOpen(false);
  }, []);

  const handleRootFolderChange = useCallback(
    ({
      path: newPath,
      rootFolderPath: newRootFolderPath,
    }: RootFolderUpdated) => {
      setIsRootFolderModalOpen(false);
      setRootFolderPath(newRootFolderPath);
      handleInputChange({ name: 'path', value: newPath });
    },
    [handleInputChange]
  );

  const handleCancelPress = useCallback(() => {
    setIsConfirmMoveModalOpen(false);
  }, []);

  const handleSavePress = useCallback(() => {
    if (isPathChanging && !isConfirmMoveModalOpen) {
      setIsConfirmMoveModalOpen(true);
    } else {
      setIsConfirmMoveModalOpen(false);

      saveSeries({
        ...series,
        ...pendingChanges,
      });
    }
  }, [
    series,
    isPathChanging,
    isConfirmMoveModalOpen,
    pendingChanges,
    saveSeries,
  ]);

  const handleMovePlatformPress = useCallback(() => {
    setIsConfirmMoveModalOpen(false);

    saveSeries({
      ...series,
      ...pendingChanges,
    });
  }, [series, pendingChanges, saveSeries]);

  useEffect(() => {
    if (!isSaving && wasSaving && !saveError) {
      if (convertExistingCompression && isCompressionChanging) {
        executeCommand({
          name: CommandNames.ConvertPlatformCompression,
          platformId,
        });
      }

      onModalClose();
    }
  }, [
    isSaving,
    wasSaving,
    saveError,
    convertExistingCompression,
    isCompressionChanging,
    executeCommand,
    platformId,
    onModalClose,
  ]);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {translate('EditPlatformModalHeader', { title })}
      </ModalHeader>

      <ModalBody>
        <Form {...otherSettings}>
          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('Monitored')}</FormLabel>

            <FormInputHelpText text={translate('MonitoredGamesHelpText')} />
            <FormInput
              type={inputTypes.CHECK}
              name="monitored"
              {...settings.monitored}
              onChange={handleInputChange}
            />
          </FormRow>

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>Collection Strategy</FormLabel>
            <FormInputHelpText text="Choose 1G1R (single preferred ROM per game), 1G1R Multi-Region, or Completionist (all revisions and variants)" />
            <FormInput
              type={inputTypes.SELECT}
              name="collectionStrategy"
              values={COLLECTION_STRATEGY_OPTIONS}
              // eslint-disable-next-line @typescript-eslint/no-explicit-any
              {...(settings as any).collectionStrategy}
              onChange={handleInputChange}
            />
          </FormRow>

          {/* eslint-disable-next-line @typescript-eslint/no-explicit-any */}
          {String((settings as any).collectionStrategy?.value) !==
            'preservationist' && (
            <>
              <FormRow size={sizes.MEDIUM}>
                <FormLabel>1G1R Revision Preference</FormLabel>
                <FormInputHelpText text="Which ROM revision to monitor in 1G1R mode when multiple revisions exist (Prototypes & Betas are never chosen as initial retail releases)" />
                <FormInput
                  type={inputTypes.SELECT}
                  name="revisionPreference"
                  values={REVISION_PREFERENCE_OPTIONS}
                  // eslint-disable-next-line @typescript-eslint/no-explicit-any
                  {...(settings as any).revisionPreference}
                  onChange={handleInputChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Pinned Version / Revision</FormLabel>
                <FormInputHelpText text="Optional revision or version tag to pin (e.g. Rev A, Rev 1, v1.1)" />
                <FormInput
                  type={inputTypes.TEXT}
                  name="pinnedVersion"
                  // eslint-disable-next-line @typescript-eslint/no-explicit-any
                  {...(settings as any).pinnedVersion}
                  onChange={handleInputChange}
                />
              </FormRow>

              {hasEncryptedAndDecryptedCollections(series) ? (
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>ROM Encryption Preference</FormLabel>
                  <FormInputHelpText text="Choose whether to monitor Decrypted or Encrypted ROMs in 1G1R mode (Completionist automatically monitors both)." />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="encryptionPreference"
                    values={ENCRYPTION_PREFERENCE_OPTIONS}
                    // eslint-disable-next-line @typescript-eslint/no-explicit-any
                    {...(settings as any).encryptionPreference}
                    onChange={handleInputChange}
                  />
                </FormRow>
              ) : null}
            </>
          )}

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>
              {translate('Path')}

              {pendingPath ? (
                <SeriesMovePending
                  className={styles.labelIcon}
                  pendingPath={pendingPath}
                />
              ) : null}
            </FormLabel>

            <FormInput
              type={inputTypes.PATH}
              name="path"
              {...settings.path}
              buttons={[
                <FormInputButton
                  key="fileBrowser"
                  kind={kinds.DEFAULT}
                  title={translate('RootFolder')}
                  onPress={handleRootFolderPress}
                >
                  <Icon name={icons.ROOT_FOLDER} />
                </FormInputButton>,
              ]}
              includeFiles={false}
              onChange={handleInputChange}
            />
          </FormRow>

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>Enable Compression</FormLabel>
            <FormInputHelpText text="Compress imported ROMs (.zip) and optical discs (.chd / .rvz / .xiso.iso). Disable to keep raw uncompressed files." />
            <FormInput
              type={inputTypes.CHECK}
              name="enableCompression"
              value={currentCompressionEnabled}
              onChange={handleInputChange}
            />
          </FormRow>

          {isCompressionChanging ? (
            <FormRow size={sizes.MEDIUM}>
              <FormLabel>Convert Existing Library</FormLabel>
              <FormInputHelpText
                text={
                  currentCompressionEnabled
                    ? 'Compress existing uncompressed ROMs/discs in the background after saving.'
                    : 'Decompress existing compressed ROMs/discs in the background after saving.'
                }
              />
              <FormInput
                type={inputTypes.CHECK}
                name="convertExistingCompression"
                value={convertExistingCompression}
                onChange={handleConvertExistingCompressionChange}
              />
            </FormRow>
          ) : null}

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('Tags')}</FormLabel>

            <FormInput
              type={inputTypes.TAG}
              name="tags"
              {...settings.tags}
              onChange={handleInputChange}
            />
          </FormRow>
        </Form>
      </ModalBody>

      <ModalFooter>
        <Button
          className={styles.deleteButton}
          kind={kinds.DANGER}
          onPress={onDeletePlatformPress}
        >
          {translate('Delete')}
        </Button>

        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerErrorButton
          error={saveError}
          isSpinning={isSaving}
          onPress={handleSavePress}
        >
          {translate('Save')}
        </SpinnerErrorButton>
      </ModalFooter>

      <RootFolderModal
        isOpen={isRootFolderModalOpen}
        platformId={platformId}
        languageId={settings.language.value.id}
        rootFolderPath={rootFolderPath}
        onSavePress={handleRootFolderChange}
        onModalClose={handleRootFolderModalClose}
      />

      <MovePlatformModal
        originalPath={path}
        destinationPath={pendingChanges.path}
        isOpen={isConfirmMoveModalOpen}
        onModalClose={handleCancelPress}
        onSavePress={handleSavePress}
        onMovePlatformPress={handleMovePlatformPress}
      />
    </ModalContent>
  );
}

export default EditPlatformModalContent;
