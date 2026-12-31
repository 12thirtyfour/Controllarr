import React, { useCallback, useEffect } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import { inputTypes, kinds } from 'Helpers/Props';
import { useManageMediaManagementSettings } from 'Settings/MediaManagement/useMediaManagementSettings';
import { InputChanged } from 'typings/inputs';
import {
  OnChildStateChange,
  SetChildSave,
} from 'typings/Settings/SettingsState';
import translate from 'Utilities/String/translate';
import { useManageIndexerSettings } from './useIndexerSettings';

interface IndexerOptionsProps {
  setChildSave: SetChildSave;
  onChildStateChange: OnChildStateChange;
}

function IndexerOptions({
  setChildSave,
  onChildStateChange,
}: IndexerOptionsProps) {
  const {
    isFetching,
    isFetched,
    isSaving,
    error,
    settings,
    hasSettings,
    hasPendingChanges,
    saveSettings,
    updateSetting,
  } = useManageIndexerSettings();

  const {
    settings: mediaSettings,
    hasPendingChanges: hasMediaPendingChanges,
    isSaving: isSavingMedia,
    saveSettings: saveMediaSettings,
    updateSetting: updateMediaSetting,
  } = useManageMediaManagementSettings();

  const handleInputChange = useCallback(
    ({ name, value }: InputChanged) => {
      // @ts-expect-error - InputChanged name/value are not typed as keyof IndexerSettingsModel
      updateSetting(name, value);
    },
    [updateSetting]
  );

  const handleGitHubTokenChange = useCallback(
    ({ value }: InputChanged<string>) => {
      updateMediaSetting('gitHubToken', value ?? '');
    },
    [updateMediaSetting]
  );

  const handleSaveAll = useCallback(() => {
    if (hasPendingChanges) {
      saveSettings();
    }

    if (hasMediaPendingChanges) {
      saveMediaSettings();
    }
  }, [
    hasMediaPendingChanges,
    hasPendingChanges,
    saveMediaSettings,
    saveSettings,
  ]);

  useEffect(() => {
    setChildSave(handleSaveAll);
  }, [handleSaveAll, setChildSave]);

  useEffect(() => {
    onChildStateChange({
      isSaving: isSaving || isSavingMedia,
      hasPendingChanges: hasPendingChanges || hasMediaPendingChanges,
    });
  }, [
    hasMediaPendingChanges,
    hasPendingChanges,
    isSaving,
    isSavingMedia,
    onChildStateChange,
  ]);

  return (
    <FieldSet
      legend={translate('Options')}
      caption={translate('IndexerOptionsCaption')}
    >
      {isFetching ? <LoadingIndicator /> : null}
      {!isFetching && error ? (
        <Alert kind={kinds.DANGER}>
          {translate('IndexerOptionsLoadError')}
        </Alert>
      ) : null}
      {hasSettings && isFetched && !error ? (
        <Form>
          <FormRow>
            <FormLabel>{translate('MinimumAge')} (Usenet)</FormLabel>
            <FormInputHelpText
              text={`${translate(
                'MinimumAgeHelpText'
              )} Applies to Usenet indexers only.`}
            />
            <FormInput
              type={inputTypes.NUMBER}
              name="minimumAge"
              min={0}
              unit="minutes"
              onChange={handleInputChange}
              {...settings.minimumAge}
            />
          </FormRow>

          <FormRow>
            <FormLabel>{translate('Retention')} (Usenet)</FormLabel>
            <FormInputHelpText
              text={`${translate(
                'RetentionHelpText'
              )} Applies to Usenet indexers only.`}
            />
            <FormInput
              type={inputTypes.NUMBER}
              name="retention"
              min={0}
              unit="days"
              onChange={handleInputChange}
              {...settings.retention}
            />
          </FormRow>

          <FormRow>
            <FormLabel>
              {translate('RssSyncInterval')} (Usenet / Torrent)
            </FormLabel>
            <FormInputHelpText
              text={`${translate(
                'RssSyncIntervalHelpText'
              )} Does not apply to Internet Archive HTTP searches.`}
            />
            <FormInput
              type={inputTypes.NUMBER}
              name="rssSyncInterval"
              min={0}
              unit="minutes"
              onChange={handleInputChange}
              {...settings.rssSyncInterval}
            />
          </FormRow>

          <FormRow>
            <FormLabel>GitHub Personal Access Token (Optional)</FormLabel>
            <FormInputHelpText text="Optional token (no scopes required for public repos) to raise GitHub API rate limits when searching for ROM hacks and homebrew" />
            <FormInput
              type={inputTypes.PASSWORD}
              name="gitHubToken"
              value={mediaSettings.gitHubToken?.value ?? ''}
              placeholder="ghp_... or github_pat_..."
              onChange={handleGitHubTokenChange}
            />
          </FormRow>
        </Form>
      ) : null}
    </FieldSet>
  );
}

export default IndexerOptions;
