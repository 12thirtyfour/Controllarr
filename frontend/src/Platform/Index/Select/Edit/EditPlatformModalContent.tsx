import React, { useCallback, useState } from 'react';
import { useSelect } from 'App/Select/SelectContext';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import { EnhancedSelectInputValue } from 'Components/Form/Select/EnhancedSelectInput';
import Button from 'Components/Link/Button';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { inputTypes } from 'Helpers/Props';
import Language from 'Language/Language';
import MovePlatformModal from 'Platform/MovePlatform/MovePlatformModal';
import { InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import styles from './EditPlatformModalContent.module.css';

interface SavePayload {
  language?: Language;
  monitored?: boolean;
  rootFolderPath?: string;
  moveFiles?: boolean;
}

export interface EditPlatformModalContentProps {
  onSavePress(payload: object): void;
  onModalClose(): void;
}

const NO_CHANGE = 'noChange';

const monitoredOptions: EnhancedSelectInputValue<string>[] = [
  {
    key: NO_CHANGE,
    get value() {
      return translate('NoChange');
    },
    isDisabled: true,
  },
  {
    key: 'monitored',
    get value() {
      return translate('Monitored');
    },
  },
  {
    key: 'unmonitored',
    get value() {
      return translate('Unmonitored');
    },
  },
];

function EditPlatformModalContent(props: EditPlatformModalContentProps) {
  const { onSavePress, onModalClose } = props;

  const [language, setLanguage] = useState<Language | string>(NO_CHANGE);
  const [monitored, setMonitored] = useState(NO_CHANGE);
  const [rootFolderPath, setRootFolderPath] = useState(NO_CHANGE);
  const [isConfirmMoveModalOpen, setIsConfirmMoveModalOpen] = useState(false);
  const { selectedCount } = useSelect();

  const save = useCallback(
    (moveFiles: boolean) => {
      let hasChanges = false;
      const payload: SavePayload = {};

      if (language !== NO_CHANGE) {
        hasChanges = true;
        payload.language = language as Language;
      }

      if (monitored !== NO_CHANGE) {
        hasChanges = true;
        payload.monitored = monitored === 'monitored';
      }

      if (rootFolderPath !== NO_CHANGE) {
        hasChanges = true;
        payload.rootFolderPath = rootFolderPath;
        payload.moveFiles = moveFiles;
      }

      if (hasChanges) {
        onSavePress(payload);
      }

      onModalClose();
    },
    [language, monitored, rootFolderPath, onSavePress, onModalClose]
  );

  const onInputChange = useCallback(
    ({ name, value }: InputChanged) => {
      switch (name) {
        case 'language':
          setLanguage(value as Language);
          break;
        case 'monitored':
          setMonitored(value as string);
          break;
        case 'rootFolderPath':
          setRootFolderPath(value as string);
          break;
        default:
          console.warn('EditPlatformModalContent Unknown Input');
      }
    },
    [setMonitored]
  );

  const onSavePressWrapper = useCallback(() => {
    if (rootFolderPath === NO_CHANGE) {
      save(false);
    } else {
      setIsConfirmMoveModalOpen(true);
    }
  }, [rootFolderPath, save]);

  const onCancelPress = useCallback(() => {
    setIsConfirmMoveModalOpen(false);
  }, [setIsConfirmMoveModalOpen]);

  const onDoNotMovePlatformPress = useCallback(() => {
    setIsConfirmMoveModalOpen(false);
    save(false);
  }, [setIsConfirmMoveModalOpen, save]);

  const onMovePlatformPress = useCallback(() => {
    setIsConfirmMoveModalOpen(false);
    save(true);
  }, [setIsConfirmMoveModalOpen, save]);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{translate('EditSelectedPlatform')}</ModalHeader>
      <ModalBody>
        <FormRow>
          <FormLabel>{translate('Language')}</FormLabel>

          <FormInputHelpText text={translate('PlatformLanguageHelpText')} />
          <FormInput
            type={inputTypes.LANGUAGE_SELECT}
            name="language"
            value={language}
            includeNoChange={true}
            includeNoChangeDisabled={false}
            onChange={onInputChange}
          />
        </FormRow>

        <FormRow>
          <FormLabel>{translate('Monitored')}</FormLabel>

          <FormInput
            type={inputTypes.SELECT}
            name="monitored"
            value={monitored}
            values={monitoredOptions}
            onChange={onInputChange}
          />
        </FormRow>

        <FormRow>
          <FormLabel>{translate('RootFolder')}</FormLabel>
          <FormInputHelpText
            text={translate('PlatformEditRootFolderHelpText')}
          />
          <FormInput
            type={inputTypes.ROOT_FOLDER_SELECT}
            name="rootFolderPath"
            value={rootFolderPath}
            includeNoChange={true}
            includeNoChangeDisabled={false}
            selectedValueOptions={{ includeFreeSpace: false }}
            onChange={onInputChange}
          />
        </FormRow>
      </ModalBody>
      <ModalFooter className={styles.modalFooter}>
        <div className={styles.selected}>
          {translate('CountPlatformSelected', { count: selectedCount })}
        </div>

        <div className={styles.buttons}>
          <Button onPress={onModalClose}>{translate('Cancel')}</Button>

          <Button onPress={onSavePressWrapper}>
            {translate('ApplyChanges')}
          </Button>
        </div>
      </ModalFooter>
      <MovePlatformModal
        isOpen={isConfirmMoveModalOpen}
        destinationRootFolder={rootFolderPath}
        onModalClose={onCancelPress}
        onSavePress={onDoNotMovePlatformPress}
        onMovePlatformPress={onMovePlatformPress}
      />
    </ModalContent>
  );
}

export default EditPlatformModalContent;
