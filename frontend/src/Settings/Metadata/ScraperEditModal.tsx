import React from 'react';
import Alert from 'Components/Alert';
import CheckInput from 'Components/Form/CheckInput';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { inputTypes, kinds, sizes } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import {
  MetadataScraperConfig,
  MetadataScraperTestResult,
} from './MetadataSettingsTypes';

interface ScraperEditModalProps {
  scraper: MetadataScraperConfig | null;
  testResult: MetadataScraperTestResult | null;
  isTesting: boolean;
  onFieldChange: (payload: InputChanged) => void;
  onTestConnection: (scraper: MetadataScraperConfig) => void;
  onSavePress: () => void;
  onModalClose: () => void;
}

function ScraperEditModal({
  scraper,
  testResult,
  isTesting,
  onFieldChange,
  onTestConnection,
  onSavePress,
  onModalClose,
}: ScraperEditModalProps) {
  const handleTestConnectionPress = React.useCallback(() => {
    if (scraper) {
      onTestConnection(scraper);
    }
  }, [onTestConnection, scraper]);

  return (
    <Modal
      isOpen={Boolean(scraper)}
      size={sizes.MEDIUM}
      onModalClose={onModalClose}
    >
      {scraper ? (
        <ModalContent onModalClose={onModalClose}>
          <ModalHeader>Edit Metadata Scraper - {scraper.name}</ModalHeader>

          <ModalBody>
            <Form>
              <Alert kind={kinds.INFO}>{scraper.description}</Alert>

              {testResult ? (
                <Alert kind={testResult.success ? kinds.SUCCESS : kinds.DANGER}>
                  {testResult.message}
                  {testResult.quotaSummary
                    ? ` (${testResult.quotaSummary})`
                    : ''}
                </Alert>
              ) : null}

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Enable</FormLabel>
                <FormInputHelpText text="Enable this metadata and artwork scraper" />
                <CheckInput
                  name={`${scraper.id}_enabled`}
                  value={scraper.enabled}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Priority (1 = Highest)</FormLabel>
                <FormInputHelpText text="Lower numbers run first; Controllarr cascades to the next scraper for any missing assets" />
                <FormInput
                  type={inputTypes.NUMBER}
                  name={`${scraper.id}_priority`}
                  value={scraper.priority}
                  min={1}
                  max={10}
                  onChange={onFieldChange}
                />
              </FormRow>

              {scraper.id === 'screenscraper' ? (
                <>
                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>ScreenScraper Username</FormLabel>
                    <FormInputHelpText text="Your registered ScreenScraper.fr member username" />
                    <FormInput
                      type={inputTypes.TEXT}
                      name={`${scraper.id}_username`}
                      value={scraper.username}
                      placeholder="ScreenScraper username"
                      onChange={onFieldChange}
                    />
                  </FormRow>

                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>ScreenScraper Password</FormLabel>
                    <FormInputHelpText text="Your ScreenScraper.fr account password" />
                    <FormInput
                      type={inputTypes.PASSWORD}
                      name={`${scraper.id}_password`}
                      value={scraper.password}
                      placeholder="ScreenScraper password"
                      onChange={onFieldChange}
                    />
                  </FormRow>

                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>ScreenScraper Developer ID</FormLabel>
                    <FormInputHelpText text="Registered developer ID (devid) required by ScreenScraper API v2 (falls back to CONTROLLARR_SCREENSCRAPER_DEVID if empty)" />
                    <FormInput
                      type={inputTypes.TEXT}
                      name={`${scraper.id}_devId`}
                      value={scraper.devId}
                      placeholder="ScreenScraper Developer ID"
                      onChange={onFieldChange}
                    />
                  </FormRow>

                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>ScreenScraper Developer Password</FormLabel>
                    <FormInputHelpText text="Registered developer password (devpassword) required by ScreenScraper API v2 (falls back to CONTROLLARR_SCREENSCRAPER_DEVPASSWORD if empty)" />
                    <FormInput
                      type={inputTypes.PASSWORD}
                      name={`${scraper.id}_devPassword`}
                      value={scraper.devPassword}
                      placeholder="ScreenScraper Developer Password"
                      onChange={onFieldChange}
                    />
                  </FormRow>
                </>
              ) : null}

              {scraper.id === 'igdb' ? (
                <>
                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>Twitch / IGDB Client ID</FormLabel>
                    <FormInputHelpText text="Client ID from the Twitch Developer Console (dev.twitch.tv)" />
                    <FormInput
                      type={inputTypes.TEXT}
                      name={`${scraper.id}_clientId`}
                      value={scraper.clientId}
                      placeholder="Twitch Client ID"
                      onChange={onFieldChange}
                    />
                  </FormRow>

                  <FormRow size={sizes.MEDIUM}>
                    <FormLabel>Twitch / IGDB Client Secret</FormLabel>
                    <FormInputHelpText text="Client Secret from the Twitch Developer Console" />
                    <FormInput
                      type={inputTypes.PASSWORD}
                      name={`${scraper.id}_clientSecret`}
                      value={scraper.clientSecret}
                      placeholder="Twitch Client Secret"
                      onChange={onFieldChange}
                    />
                  </FormRow>
                </>
              ) : null}

              {scraper.id === 'thegamesdb' ? (
                <FormRow size={sizes.MEDIUM}>
                  <FormLabel>TheGamesDB API Key</FormLabel>
                  <FormInputHelpText text="Public or private API key from thegamesdb.net" />
                  <FormInput
                    type={inputTypes.PASSWORD}
                    name={`${scraper.id}_apiKey`}
                    value={scraper.apiKey}
                    placeholder="TheGamesDB API Key"
                    onChange={onFieldChange}
                  />
                </FormRow>
              ) : null}

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Publishing &amp; Release Metadata</FormLabel>
                <FormInputHelpText text="Synopsis, release date, developer, publisher, and genres" />
                <CheckInput
                  name={`${scraper.id}_publishingMetadata`}
                  value={scraper.publishingMetadata}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>2D Box Art (media/box2d)</FormLabel>
                <FormInputHelpText text="Regional 2D front box art" />
                <CheckInput
                  name={`${scraper.id}_boxArt2d`}
                  value={scraper.boxArt2d}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>3D Box Art Renders (media/box3d)</FormLabel>
                <FormInputHelpText text="Angled 3D box art renders" />
                <CheckInput
                  name={`${scraper.id}_boxArt3d`}
                  value={scraper.boxArt3d}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Gameplay Screenshots (media/screenshots)</FormLabel>
                <FormInputHelpText text="In-game gameplay screenshots" />
                <CheckInput
                  name={`${scraper.id}_screenshots`}
                  value={scraper.screenshots}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Title Screens (media/titlescreens)</FormLabel>
                <FormInputHelpText text="Title screen captures" />
                <CheckInput
                  name={`${scraper.id}_titleScreens`}
                  value={scraper.titleScreens}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Clear Logos / Wheel Art (media/marquee)</FormLabel>
                <FormInputHelpText text="Transparent clear logos / marquee art" />
                <CheckInput
                  name={`${scraper.id}_clearLogos`}
                  value={scraper.clearLogos}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>
                  Gameplay Video Previews (media/videos/*.mp4)
                </FormLabel>
                <FormInputHelpText text="Short gameplay video snaps (.mp4)" />
                <CheckInput
                  name={`${scraper.id}_videoPreviews`}
                  value={scraper.videoPreviews}
                  onChange={onFieldChange}
                />
              </FormRow>

              <FormRow size={sizes.MEDIUM}>
                <FormLabel>Instruction Manuals (media/manuals/*.pdf)</FormLabel>
                <FormInputHelpText text="Scanned instruction manuals (.pdf)" />
                <CheckInput
                  name={`${scraper.id}_manualsPdf`}
                  value={scraper.manualsPdf}
                  onChange={onFieldChange}
                />
              </FormRow>
            </Form>
          </ModalBody>

          <ModalFooter>
            <Button isDisabled={isTesting} onPress={handleTestConnectionPress}>
              {isTesting ? 'Testing...' : 'Test Connection'}
            </Button>
            <Button onPress={onModalClose}>{translate('Cancel')}</Button>
            <Button kind={kinds.PRIMARY} onPress={onSavePress}>
              {translate('Save')}
            </Button>
          </ModalFooter>
        </ModalContent>
      ) : null}
    </Modal>
  );
}

export default ScraperEditModal;
