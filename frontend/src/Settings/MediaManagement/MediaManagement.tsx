import React, { useCallback, useRef, useState } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import { EnhancedSelectInputValue } from 'Components/Form/Select/EnhancedSelectInput';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import SectionHeading from 'Components/SectionHeading';
import { inputTypes, kinds, sizes } from 'Helpers/Props';
import RootFolders from 'RootFolder/RootFolders';
import { useShowAdvancedSettings } from 'Settings/advancedSettingsStore';
import settingsStyles from 'Settings/Settings.module.css';
import SettingsPage from 'Settings/SettingsPage';
import { useIsWindows } from 'System/Status/useSystemStatus';
import { InputChanged } from 'typings/inputs';
import { SettingsStateChange } from 'typings/Settings/SettingsState';
import translate from 'Utilities/String/translate';
import Naming from './Naming/Naming';
import AddRootFolder from './RootFolder/AddRootFolder';
import {
  MediaManagementSettingsModel,
  useManageMediaManagementSettings,
} from './useMediaManagementSettings';

const rescanAfterRefreshOptions: EnhancedSelectInputValue<string>[] = [
  {
    key: 'always',
    get value() {
      return translate('Always');
    },
  },
  {
    key: 'afterManual',
    get value() {
      return translate('AfterManualRefresh');
    },
  },
  {
    key: 'never',
    get value() {
      return translate('Never');
    },
  },
];

const cartridgeArchiveFormatOptions: EnhancedSelectInputValue<string>[] = [
  { key: 'zip', value: 'ZIP' },
  { key: '7z', value: '7-Zip (7z)' },
  { key: 'raw', value: 'Raw (Uncompressed)' },
];

const discArchiveFormatOptions: EnhancedSelectInputValue<string>[] = [
  { key: 'chd', value: 'CHD (Compressed Hunks of Data)' },
  { key: 'rvz', value: 'RVZ (Dolphin GameCube/Wii)' },
  { key: 'cso', value: 'CSO (Compressed ISO)' },
  { key: 'raw', value: 'Raw (ISO / CUE+BIN)' },
];

const unverifiedRomPolicyOptions: EnhancedSelectInputValue<string>[] = [
  { key: 'reject', value: 'Reject (Block Import)' },
  { key: 'quarantine', value: 'Quarantine (Move to Review Folder)' },
  { key: 'importUnverified', value: 'Import Unverified (Flag in Library)' },
];

function MediaManagement() {
  const showAdvancedSettings = useShowAdvancedSettings();
  const isWindows = useIsWindows();

  const {
    isFetching,
    isFetched: isPopulated,
    isSaving,
    error,
    settings,
    hasSettings,
    hasPendingChanges,
    validationErrors,
    validationWarnings,
    saveSettings: saveMediaManagementSettings,
    updateSetting,
  } = useManageMediaManagementSettings();

  const [naming, setNaming] = useState<SettingsStateChange>({
    isSaving: false,
    hasPendingChanges: false,
  });

  const saveSettings = useRef<{
    naming: () => void;
  }>({
    naming: () => {},
  });

  const handleSetNamingSave = useCallback((saveCallback: () => void) => {
    saveSettings.current.naming = saveCallback;
  }, []);

  const handleSavePress = useCallback(() => {
    saveMediaManagementSettings();
    saveSettings.current.naming();
  }, [saveMediaManagementSettings]);

  const handleInputChange = useCallback(
    (change: InputChanged) => {
      updateSetting(
        change.name as keyof MediaManagementSettingsModel,
        change.value as MediaManagementSettingsModel[keyof MediaManagementSettingsModel]
      );
    },
    [updateSetting]
  );

  return (
    <SettingsPage
      title={translate('MediaManagementSettings')}
      isSaving={isSaving || naming.isSaving}
      hasPendingChanges={naming.hasPendingChanges || hasPendingChanges}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Settings')}
            title={translate('MediaManagement')}
          />

          <Naming
            setChildSave={handleSetNamingSave}
            onChildStateChange={setNaming}
          />

          {isFetching ? (
            <FieldSet legend={translate('NamingSettings')}>
              <LoadingIndicator />
            </FieldSet>
          ) : null}

          {!isFetching && error ? (
            <FieldSet legend={translate('NamingSettings')}>
              <Alert kind={kinds.DANGER}>
                {translate('MediaManagementSettingsLoadError')}
              </Alert>
            </FieldSet>
          ) : null}

          {hasSettings && isPopulated && !error ? (
            <Form
              id="mediaManagementSettings"
              validationErrors={validationErrors}
              validationWarnings={validationWarnings}
            >
              {showAdvancedSettings ? (
                <FieldSet
                  legend={translate('Folders')}
                  caption={translate('FoldersCaption')}
                >
                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>
                      {translate('CreateEmptyPlatformFolders')}
                    </FormLabel>
                    <FormInputHelpText
                      text={translate('CreateEmptyPlatformFoldersHelpText')}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="createEmptySeriesFolders"
                      onChange={handleInputChange}
                      {...settings.createEmptySeriesFolders}
                    />
                  </FormRow>

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>{translate('DeleteEmptyFolders')}</FormLabel>
                    <FormInputHelpText
                      text={translate('DeleteEmptyPlatformFoldersHelpText')}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="deleteEmptyFolders"
                      onChange={handleInputChange}
                      {...settings.deleteEmptyFolders}
                    />
                  </FormRow>
                </FieldSet>
              ) : null}

              <FieldSet
                legend={translate('Importing')}
                caption={translate('ImportingCaption')}
              >
                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>
                      {translate('SkipFreeSpaceCheckWhenGrabbing')}
                    </FormLabel>
                    <FormInputHelpText
                      text={translate('SkipFreeSpaceCheckWhenGrabbingHelpText')}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="skipFreeSpaceCheckWhenGrabbing"
                      onChange={handleInputChange}
                      {...settings.skipFreeSpaceCheckWhenGrabbing}
                    />
                  </FormRow>

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>
                      {translate('SkipFreeSpaceCheckWhenImporting')}
                    </FormLabel>
                    <FormInputHelpText
                      text={translate(
                        'SkipFreeSpaceCheckWhenImportingHelpText'
                      )}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="skipFreeSpaceCheckWhenImporting"
                      onChange={handleInputChange}
                      {...settings.skipFreeSpaceCheckWhenImporting}
                    />
                  </FormRow>

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>{translate('MinimumFreeSpace')}</FormLabel>
                    <FormInputHelpText
                      text={translate('MinimumFreeSpaceHelpText')}
                    />
                    <FormInput
                      type={inputTypes.NUMBER}
                      unit="MB"
                      name="minimumFreeSpaceWhenImporting"
                      onChange={handleInputChange}
                      {...settings.minimumFreeSpaceWhenImporting}
                    />
                  </FormRow>

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>
                      {translate('UseHardlinksInsteadOfCopy')}
                    </FormLabel>
                    <FormInputHelpText
                      text={translate('CopyUsingHardlinksPlatformHelpText')}
                    />
                    <FormInputHelpText
                      text={translate('CopyUsingHardlinksHelpTextWarning')}
                      isWarning={true}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="copyUsingHardlinks"
                      onChange={handleInputChange}
                      {...settings.copyUsingHardlinks}
                    />
                  </FormRow>

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>{translate('ImportUsingScript')}</FormLabel>
                    <FormInputHelpText
                      text={translate('ImportUsingScriptHelpText')}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="useScriptImport"
                      onChange={handleInputChange}
                      {...settings.useScriptImport}
                    />
                  </FormRow>

                  {settings.useScriptImport?.value ? (
                    <FormRow
                      advancedSettings={showAdvancedSettings}
                      isAdvanced={true}
                    >
                      <FormLabel>{translate('ImportScriptPath')}</FormLabel>
                      <FormInputHelpText
                        text={translate('ImportScriptPathHelpText')}
                      />
                      <FormInput
                        type={inputTypes.PATH}
                        includeFiles={true}
                        name="scriptImportPath"
                        onChange={handleInputChange}
                        {...settings.scriptImportPath}
                      />
                    </FormRow>
                  ) : null}

                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>{translate('ImportExtraFiles')}</FormLabel>
                    <FormInputHelpText
                      text={translate('ImportExtraFilesGameHelpText')}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="importExtraFiles"
                      onChange={handleInputChange}
                      {...settings.importExtraFiles}
                    />
                  </FormRow>

                  {settings.importExtraFiles?.value ? (
                    <FormRow
                      advancedSettings={showAdvancedSettings}
                      isAdvanced={true}
                    >
                      <FormLabel>{translate('ImportExtraFiles')}</FormLabel>
                      <FormInputHelpText
                        text={translate('ExtraFileExtensionsHelpText')}
                      />
                      <FormInputHelpText
                        text={translate('ExtraFileExtensionsHelpTextsExamples')}
                      />
                      <FormInput
                        type={inputTypes.TEXT}
                        name="extraFileExtensions"
                        onChange={handleInputChange}
                        {...settings.extraFileExtensions}
                      />
                    </FormRow>
                  ) : null}

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                  >
                    <FormLabel>{translate('UserRejectedExtensions')}</FormLabel>
                    <FormInputHelpText
                      text={translate('UserRejectedExtensionsHelpText')}
                    />
                    <FormInputHelpText
                      text={translate('UserRejectedExtensionsTextsExamples')}
                    />
                    <FormInput
                      type={inputTypes.TEXT}
                      name="userRejectedExtensions"
                      onChange={handleInputChange}
                      {...settings.userRejectedExtensions}
                    />
                  </FormRow>
                </FieldSet>

              <FieldSet
                legend="Compression & Hash Verification Policy"
                caption="Configure per-media archival formats, external compression tools, and DAT hash verification handling."
              >
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Cartridge Archive Format</FormLabel>
                  <FormInputHelpText text="Target archive format for cartridge-based ROMs upon import." />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="cartridgeArchiveFormat"
                    values={cartridgeArchiveFormatOptions}
                    onChange={handleInputChange}
                    {...settings.cartridgeArchiveFormat}
                  />
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Disc Archive Format</FormLabel>
                  <FormInputHelpText text="Target archival format for optical disc images upon import." />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="discArchiveFormat"
                    values={discArchiveFormatOptions}
                    onChange={handleInputChange}
                    {...settings.discArchiveFormat}
                  />
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>Unverified ROM Policy</FormLabel>
                  <FormInputHelpText text="Action to take when an imported ROM does not match any verified No-Intro, Redump, or TOSEC DAT hash." />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="unverifiedRomPolicy"
                    values={unverifiedRomPolicyOptions}
                    onChange={handleInputChange}
                    {...settings.unverifiedRomPolicy}
                  />
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>chdman Path</FormLabel>
                  <FormInputHelpText text="Optional full path to the chdman executable. Leave blank to resolve from system PATH." />
                  <FormInput
                    type={inputTypes.PATH}
                    includeFiles={true}
                    name="chdmanPath"
                    onChange={handleInputChange}
                    {...settings.chdmanPath}
                  />
                </FormRow>

                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>dolphin-tool Path</FormLabel>
                  <FormInputHelpText text="Optional full path to the dolphin-tool executable for RVZ conversion. Leave blank to resolve from system PATH." />
                  <FormInput
                    type={inputTypes.PATH}
                    includeFiles={true}
                    name="dolphinToolPath"
                    onChange={handleInputChange}
                    {...settings.dolphinToolPath}
                  />
                </FormRow>
              </FieldSet>

              <FieldSet
                legend={translate('FileManagement')}
                caption={translate('FileManagementCaption')}
              >
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>{translate('UnmonitorDeletedGames')}</FormLabel>
                  <FormInputHelpText
                    text={translate('UnmonitorDeletedGamesHelpText')}
                  />
                  <FormInput
                    type={inputTypes.CHECK}
                    name="autoUnmonitorPreviouslyDownloadedGames"
                    onChange={handleInputChange}
                    {...settings.autoUnmonitorPreviouslyDownloadedGames}
                  />
                </FormRow>

                <FormRow
                  advancedSettings={showAdvancedSettings}
                  isAdvanced={true}
                >
                  <FormLabel>
                    {translate('RescanPlatformFolderAfterRefresh')}
                  </FormLabel>
                  <FormInputHelpText
                    text={translate('RescanAfterRefreshPlatformHelpText')}
                  />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="rescanAfterRefresh"
                    values={rescanAfterRefreshOptions}
                    onChange={handleInputChange}
                    {...settings.rescanAfterRefresh}
                  />
                </FormRow>

                <FormRow
                  advancedSettings={showAdvancedSettings}
                  isAdvanced={true}
                >
                  <FormLabel>{translate('RecyclingBin')}</FormLabel>
                  <FormInputHelpText text={translate('RecyclingBinHelpText')} />
                  <FormInput
                    type={inputTypes.PATH}
                    name="recycleBin"
                    includeFiles={false}
                    onChange={handleInputChange}
                    {...settings.recycleBin}
                  />
                </FormRow>

                <FormRow
                  advancedSettings={showAdvancedSettings}
                  isAdvanced={true}
                >
                  <FormLabel>{translate('RecyclingBinCleanup')}</FormLabel>
                  <FormInputHelpText
                    text={translate('RecyclingBinCleanupHelpText')}
                  />
                  <FormInput
                    type={inputTypes.NUMBER}
                    name="recycleBinCleanupDays"
                    min={0}
                    onChange={handleInputChange}
                    {...settings.recycleBinCleanupDays}
                  />
                </FormRow>
              </FieldSet>

              {showAdvancedSettings && !isWindows ? (
                <FieldSet
                  legend={translate('Permissions')}
                  caption={translate('PermissionsCaption')}
                >
                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                    size={sizes.MEDIUM}
                  >
                    <FormLabel>{translate('SetPermissions')}</FormLabel>
                    <FormInputHelpText
                      text={translate('SetPermissionsLinuxHelpText')}
                    />
                    <FormInput
                      type={inputTypes.CHECK}
                      name="setPermissionsLinux"
                      onChange={handleInputChange}
                      {...settings.setPermissionsLinux}
                    />
                  </FormRow>

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                  >
                    <FormLabel>{translate('ChmodFolder')}</FormLabel>
                    <FormInputHelpText
                      text={translate('ChmodFolderHelpText')}
                    />
                    <FormInput
                      type={inputTypes.UMASK}
                      name="chmodFolder"
                      onChange={handleInputChange}
                      {...settings.chmodFolder}
                    />
                  </FormRow>

                  <FormRow
                    advancedSettings={showAdvancedSettings}
                    isAdvanced={true}
                  >
                    <FormLabel>{translate('ChownGroup')}</FormLabel>
                    <FormInputHelpText text={translate('ChownGroupHelpText')} />
                    <FormInput
                      type={inputTypes.TEXT}
                      name="chownGroup"
                      onChange={handleInputChange}
                      {...settings.chownGroup}
                    />
                  </FormRow>
                </FieldSet>
              ) : null}
            </Form>
          ) : null}

          <SectionHeading
            title={translate('RootFolders')}
            description={translate('RootFoldersCaption')}
          />

          <RootFolders />

          <AddRootFolder />
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default MediaManagement;
