import { useQueryClient } from '@tanstack/react-query';
import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import {
  parseHiddenRegions,
  serializeHiddenRegions,
  setAddPlatformOption,
  useAddPlatformOptions,
} from 'AddPlatform/addPlatformOptionsStore';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import SelectInput, { SelectInputOption } from 'Components/Form/SelectInput';
import Link from 'Components/Link/Link';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import usePrevious from 'Helpers/Hooks/usePrevious';
import { inputTypes, sizes } from 'Helpers/Props';
import RegionOrderingSection from 'Settings/Collection/RegionOrderingSection';
import { useManageMediaManagementSettings } from 'Settings/MediaManagement/useMediaManagementSettings';
import settingsStyles from 'Settings/Settings.module.css';
import SettingsPage from 'Settings/SettingsPage';
import { InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';

const defaultLibraryStyleOptions: SelectInputOption[] = [
  { key: '1g1r', value: '1G1R (1 Game 1 ROM)' },
  {
    key: 'completionist',
    value: 'Completionist (All Revisions, Regions & Variants)',
  },
];

const default1g1rScopeOptions: SelectInputOption[] = [
  { key: 'oneGameOneRom', value: 'Per Game' },
  { key: 'oneGamePerRegionPerConsole', value: 'Per Region' },
];

const defaultRevisionPreferenceOptions: SelectInputOption[] = [
  {
    key: 'latestRevision',
    value: 'Newest / Latest Revision (Rev A, v1.1, v1.2)',
  },
  {
    key: 'initialRelease',
    value: 'Original Retail Release (Rev 0 / v1.0)',
  },
  { key: 'pinned', value: 'Pinned Version / Tag' },
];

const defaultEncryptionPreferenceOptions: SelectInputOption[] = [
  { key: 'notEncrypted', value: 'Decrypted (Recommended for Emulators)' },
  { key: 'encrypted', value: 'Encrypted (Original Hardware / 3DS / PS3)' },
  { key: 'both', value: 'Both' },
];

function CollectionSettings() {
  const queryClient = useQueryClient();
  const addOptions = useAddPlatformOptions();
  const [hasPendingChanges, setHasPendingChanges] = useState(false);
  const {
    settings: mediaSettings,
    hasPendingChanges: hasMediaPendingChanges,
    isSaving: isSavingMedia,
    saveSettings: saveMediaManagementSettings,
    updateSetting,
  } = useManageMediaManagementSettings();
  const wasSavingMedia = usePrevious(isSavingMedia);

  useEffect(() => {
    if (wasSavingMedia && !isSavingMedia) {
      queryClient.invalidateQueries({ queryKey: ['/platform'] });
      queryClient.invalidateQueries({ queryKey: ['/game'] });
      queryClient.invalidateQueries({ queryKey: ['/wanted'] });
    }
  }, [wasSavingMedia, isSavingMedia, queryClient]);

  const hiddenRegionIds = useMemo(
    () => parseHiddenRegions(mediaSettings.hiddenRegions?.value),
    [mediaSettings.hiddenRegions?.value]
  );

  const handleHiddenRegionsChange = useCallback(
    (nextHiddenIds: number[]) => {
      updateSetting('hiddenRegions', serializeHiddenRegions(nextHiddenIds));
    },
    [updateSetting]
  );
  const [onePerRegion1g1r, setOnePerRegion1g1r] = useState<boolean>(
    () =>
      String(addOptions.collectionStrategy) === 'oneGamePerRegionPerConsole' ||
      String(addOptions.collectionStrategy) === '2'
  );

  const isCompletionistDefault =
    String(addOptions.collectionStrategy) === 'preservationist' ||
    String(addOptions.collectionStrategy) === '1';

  const hydratedPrefsRef = useRef(false);
  useEffect(() => {
    if (hydratedPrefsRef.current) {
      return;
    }

    const raw = mediaSettings.collectionPreferencesJson?.value;

    if (!raw) {
      return;
    }

    hydratedPrefsRef.current = true;

    try {
      const parsed = JSON.parse(raw) as Partial<{
        collectionStrategy: string;
        revisionPreference: string;
        encryptionPreference: string;
        preferEncryptedRoms: boolean;
        enableCompression: boolean;
        trackUnlicensed: boolean;
        trackRomHacks: boolean;
        trackTranslations: boolean;
        trackHomebrew: boolean;
        trackAftermarket: boolean;
        regionOrder: number[];
      }>;

      if (parsed.collectionStrategy) {
        setAddPlatformOption(
          'collectionStrategy',
          parsed.collectionStrategy as never
        );
        setOnePerRegion1g1r(
          parsed.collectionStrategy === 'oneGamePerRegionPerConsole'
        );
      }

      if (parsed.revisionPreference) {
        setAddPlatformOption(
          'revisionPreference',
          parsed.revisionPreference as never
        );
      }

      if (parsed.encryptionPreference) {
        setAddPlatformOption(
          'encryptionPreference',
          parsed.encryptionPreference as never
        );
        setAddPlatformOption(
          'preferEncryptedRoms',
          typeof parsed.preferEncryptedRoms === 'boolean'
            ? parsed.preferEncryptedRoms
            : parsed.encryptionPreference === 'encrypted'
        );
      } else if (typeof parsed.preferEncryptedRoms === 'boolean') {
        setAddPlatformOption('preferEncryptedRoms', parsed.preferEncryptedRoms);
        setAddPlatformOption(
          'encryptionPreference',
          parsed.preferEncryptedRoms ? 'encrypted' : 'notEncrypted'
        );
      }

      if (typeof parsed.enableCompression === 'boolean') {
        setAddPlatformOption('enableCompression', parsed.enableCompression);
      }

      if (typeof parsed.trackUnlicensed === 'boolean') {
        setAddPlatformOption('trackUnlicensed', parsed.trackUnlicensed);
      }

      if (typeof parsed.trackRomHacks === 'boolean') {
        setAddPlatformOption('trackRomHacks', parsed.trackRomHacks);
      }

      if (typeof parsed.trackTranslations === 'boolean') {
        setAddPlatformOption('trackTranslations', parsed.trackTranslations);
      }

      if (typeof parsed.trackHomebrew === 'boolean') {
        setAddPlatformOption('trackHomebrew', parsed.trackHomebrew);
      }

      if (typeof parsed.trackAftermarket === 'boolean') {
        setAddPlatformOption('trackAftermarket', parsed.trackAftermarket);
      }

      if (Array.isArray(parsed.regionOrder) && parsed.regionOrder.length > 0) {
        setAddPlatformOption('regionOrder', parsed.regionOrder);
      }
    } catch {
      // Ignore malformed legacy JSON
    }
  }, [mediaSettings.collectionPreferencesJson?.value]);

  const markDirty = useCallback(() => {
    setHasPendingChanges(true);
  }, []);

  const handleSavePress = useCallback(() => {
    const serialized = JSON.stringify({
      collectionStrategy: addOptions.collectionStrategy,
      revisionPreference: addOptions.revisionPreference,
      encryptionPreference: addOptions.encryptionPreference,
      preferEncryptedRoms: addOptions.preferEncryptedRoms,
      enableCompression: addOptions.enableCompression,
      trackUnlicensed: addOptions.trackUnlicensed,
      trackRomHacks: addOptions.trackRomHacks,
      trackTranslations: addOptions.trackTranslations,
      trackHomebrew: addOptions.trackHomebrew,
      trackAftermarket: addOptions.trackAftermarket,
      regionOrder: addOptions.regionOrder,
    });

    if (
      hasPendingChanges ||
      serialized !== (mediaSettings.collectionPreferencesJson?.value ?? '')
    ) {
      updateSetting('collectionPreferencesJson', serialized);
      saveMediaManagementSettings();
    } else if (hasMediaPendingChanges) {
      saveMediaManagementSettings();
    }

    setHasPendingChanges(false);
  }, [
    addOptions.collectionStrategy,
    addOptions.enableCompression,
    addOptions.encryptionPreference,
    addOptions.preferEncryptedRoms,
    addOptions.regionOrder,
    addOptions.revisionPreference,
    addOptions.trackAftermarket,
    addOptions.trackHomebrew,
    addOptions.trackRomHacks,
    addOptions.trackTranslations,
    addOptions.trackUnlicensed,
    hasMediaPendingChanges,
    hasPendingChanges,
    mediaSettings.collectionPreferencesJson?.value,
    saveMediaManagementSettings,
    updateSetting,
  ]);

  const handleAutoDownloadRequiredBiosChange = useCallback(
    ({ value }: InputChanged<boolean>) => {
      updateSetting('autoDownloadRequiredBios', Boolean(value));
    },
    [updateSetting]
  );

  const handleDefaultLibraryStyleChange = useCallback(
    ({ value }: InputChanged<string>) => {
      if (value === 'completionist') {
        setAddPlatformOption('collectionStrategy', 'preservationist');
      } else {
        setAddPlatformOption(
          'collectionStrategy',
          onePerRegion1g1r ? 'oneGamePerRegionPerConsole' : 'oneGameOneRom'
        );
      }

      setHasPendingChanges(true);
    },
    [onePerRegion1g1r]
  );

  const handle1g1rScopeChange = useCallback(
    ({ value }: InputChanged<string>) => {
      const useMulti = value === 'oneGamePerRegionPerConsole';
      setOnePerRegion1g1r(useMulti);

      if (
        String(addOptions.collectionStrategy) !== 'preservationist' &&
        String(addOptions.collectionStrategy) !== '1'
      ) {
        setAddPlatformOption(
          'collectionStrategy',
          useMulti ? 'oneGamePerRegionPerConsole' : 'oneGameOneRom'
        );
      }

      setHasPendingChanges(true);
    },
    [addOptions.collectionStrategy]
  );

  const handleDefaultRevisionChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setAddPlatformOption('revisionPreference', String(value));
      setHasPendingChanges(true);
    },
    []
  );

  const handlePinnedVersionChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setAddPlatformOption('pinnedVersion', value);
      setHasPendingChanges(true);
    },
    []
  );

  const handleEncryptionPreferenceChange = useCallback(
    ({ value }: InputChanged<string>) => {
      const nextValue = String(value || 'notEncrypted');
      setAddPlatformOption('encryptionPreference', nextValue);
      setAddPlatformOption('preferEncryptedRoms', nextValue === 'encrypted');
      setHasPendingChanges(true);
    },
    []
  );

  const handleBooleanOptionChange = useCallback(
    ({ name, value }: InputChanged<boolean>) => {
      if (name === 'trackAftermarketAndHomebrew') {
        const checked = Boolean(value);
        setAddPlatformOption('trackHomebrew', checked);
        setAddPlatformOption('trackAftermarket', checked);
        setHasPendingChanges(true);
        return;
      }

      if (
        name === 'enableCompression' ||
        name === 'trackUnlicensed' ||
        name === 'trackRomHacks' ||
        name === 'trackTranslations'
      ) {
        setAddPlatformOption(name, Boolean(value));
        setHasPendingChanges(true);
      }
    },
    []
  );

  let defaultRevisionValue = String(
    addOptions.revisionPreference || 'latestRevision'
  );

  if (String(addOptions.revisionPreference) === '1') {
    defaultRevisionValue = 'initialRelease';
  } else if (String(addOptions.revisionPreference) === '2') {
    defaultRevisionValue = 'pinned';
  }

  let defaultEncryptionValue = String(
    addOptions.encryptionPreference || 'notEncrypted'
  );

  if (String(addOptions.encryptionPreference) === '0') {
    defaultEncryptionValue = 'notEncrypted';
  } else if (String(addOptions.encryptionPreference) === '1') {
    defaultEncryptionValue = 'encrypted';
  } else if (String(addOptions.encryptionPreference) === '2') {
    defaultEncryptionValue = 'both';
  }

  return (
    <SettingsPage
      title="Collection Settings"
      showSave={true}
      isSaving={isSavingMedia}
      hasPendingChanges={hasPendingChanges || hasMediaPendingChanges}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Settings')}
            title="Collection Settings"
          />

          <FieldSet
            legend="Default Library Curation (1G1R & Completionist)"
            caption="Set your global library curation defaults. Even if you select Completionist globally, your 1G1R preferences below will be inherited whenever you override a specific console to 1G1R."
          >
            <Form>
              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Default Collection Strategy</FormLabel>
                <FormInputHelpText text="Default collection strategy applied when adding or importing consoles/platforms" />
                <SelectInput<string>
                  name="defaultLibraryStyle"
                  value={isCompletionistDefault ? 'completionist' : '1g1r'}
                  values={defaultLibraryStyleOptions}
                  onChange={handleDefaultLibraryStyleChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>1G1R Scope</FormLabel>
                <FormInputHelpText text="Choose whether 1G1R keeps 1 preferred ROM per game across the console (Per Game) or 1 preferred ROM inside each monitored region (Per Region)" />
                <SelectInput<string>
                  name="oneGameOneRomScope"
                  value={
                    onePerRegion1g1r
                      ? 'oneGamePerRegionPerConsole'
                      : 'oneGameOneRom'
                  }
                  values={default1g1rScopeOptions}
                  onChange={handle1g1rScopeChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>1G1R Default Version Preference</FormLabel>
                <FormInputHelpText text="Which ROM version/revision to prefer in 1G1R mode (used globally or when overriding a console to 1G1R)" />
                <SelectInput<string>
                  name="defaultRevisionPreference"
                  value={defaultRevisionValue}
                  values={defaultRevisionPreferenceOptions}
                  onChange={handleDefaultRevisionChange}
                />
              </FormRow>

              {defaultRevisionValue === 'pinned' ? (
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Default Pinned Version Tag</FormLabel>
                  <FormInputHelpText text="Revision tag to pin when Pinned Version is selected (e.g. Rev A, Rev 1, v1.1)" />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="pinnedVersion"
                    value={addOptions.pinnedVersion ?? ''}
                    placeholder="e.g. Rev A, Rev 1, v1.1"
                    onChange={handlePinnedVersionChange}
                  />
                </FormRow>
              ) : null}

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>ROM Encryption Preference</FormLabel>
                <FormInputHelpText text="Choose whether to prefer decrypted ROMs (recommended for emulators), encrypted ROMs (for original hardware, 3DS, PS3), or both" />
                <SelectInput<string>
                  name="encryptionPreference"
                  value={defaultEncryptionValue}
                  values={defaultEncryptionPreferenceOptions}
                  onChange={handleEncryptionPreferenceChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Enable Compression by Default</FormLabel>
                <FormInputHelpText text="Automatically compress imported ROMs/discs using the optimal archival format for each platform (e.g. CHD for optical discs, ZIP/7z for cartridges)" />
                <FormInput
                  type={inputTypes.CHECK}
                  name="enableCompression"
                  value={addOptions.enableCompression ?? true}
                  onChange={handleBooleanOptionChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Track Unlicensed Games by Default</FormLabel>
                <FormInputHelpText text="Include unlicensed commercial and historical cartridge/disc releases when adding a new platform" />
                <FormInput
                  type={inputTypes.CHECK}
                  name="trackUnlicensed"
                  value={Boolean(addOptions.trackUnlicensed)}
                  onChange={handleBooleanOptionChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Track ROM Hacks by Default</FormLabel>
                <FormInputHelpText text="Include community ROM hacks (verified via cryptographic hash-gating) when adding a new platform" />
                <FormInput
                  type={inputTypes.CHECK}
                  name="trackRomHacks"
                  value={Boolean(addOptions.trackRomHacks)}
                  onChange={handleBooleanOptionChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Track Translations by Default</FormLabel>
                <FormInputHelpText text="Include fan translations and localization patches (verified via cryptographic hash-gating) when adding a new platform" />
                <FormInput
                  type={inputTypes.CHECK}
                  name="trackTranslations"
                  value={Boolean(addOptions.trackTranslations)}
                  onChange={handleBooleanOptionChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  Track Aftermarket &amp; Homebrew by Default
                </FormLabel>
                <FormInputHelpText text="Include modern aftermarket indie and community homebrew releases when adding a new platform" />
                <FormInput
                  type={inputTypes.CHECK}
                  name="trackAftermarketAndHomebrew"
                  value={Boolean(
                    addOptions.trackHomebrew || addOptions.trackAftermarket
                  )}
                  onChange={handleBooleanOptionChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  Automatically Download Required BIOS Files
                </FormLabel>
                <FormInputHelpText text="Automatically download the latest required BIOS/firmware files for each region when a platform is added (unchecked by default)" />
                <div style={{ marginTop: 4, fontSize: 12 }}>
                  Verify hashes or manually download firmware on the{' '}
                  <Link to="/bios">BIOS &amp; Firmware</Link> page.
                </div>
                <FormInput
                  type={inputTypes.CHECK}
                  name="autoDownloadRequiredBios"
                  value={Boolean(mediaSettings.autoDownloadRequiredBios?.value)}
                  onChange={handleAutoDownloadRequiredBiosChange}
                />
              </FormRow>
            </Form>
          </FieldSet>

          <RegionOrderingSection
            hiddenRegions={hiddenRegionIds}
            onHiddenRegionsChange={handleHiddenRegionsChange}
            onOrderChange={markDirty}
          />
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default CollectionSettings;
