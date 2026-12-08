import React, { useCallback } from 'react';
import Modal from 'Components/Modal/Modal';
import { sizes } from 'Helpers/Props';
import { useSystemStatusData } from 'System/Status/useSystemStatus';
import SetupWizardModalContent from './SetupWizardModalContent';

interface SetupWizardModalProps {
  isOpen: boolean;
  isFirstRun?: boolean;
  onModalClose: () => void;
}

export default function SetupWizardModal({
  isOpen,
  isFirstRun = false,
  onModalClose,
}: SetupWizardModalProps) {
  const { authentication } = useSystemStatusData();
  const authenticationConfigured = authentication !== 'none';

  const handleModalClose = useCallback(() => {
    if (isFirstRun && !authenticationConfigured) {
      return;
    }

    onModalClose();
  }, [isFirstRun, authenticationConfigured, onModalClose]);

  return (
    <Modal
      size={sizes.LARGE}
      isOpen={isOpen}
      closeOnBackgroundClick={false}
      onModalClose={handleModalClose}
    >
      <SetupWizardModalContent
        isFirstRun={isFirstRun}
        onModalClose={handleModalClose}
      />
    </Modal>
  );
}
