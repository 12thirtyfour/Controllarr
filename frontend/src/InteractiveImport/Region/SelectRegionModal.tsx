import React from 'react';
import Modal from 'Components/Modal/Modal';
import SelectRegionModalContent from './SelectRegionModalContent';

interface SelectRegionModalProps {
  isOpen: boolean;
  modalTitle: string;
  platformId?: number;
  onSeasonSelect(regionNumber: number): void;
  onModalClose(): void;
}

function SelectRegionModal(props: SelectRegionModalProps) {
  const { isOpen, modalTitle, platformId, onSeasonSelect, onModalClose } =
    props;

  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      <SelectRegionModalContent
        modalTitle={modalTitle}
        platformId={platformId}
        onSeasonSelect={onSeasonSelect}
        onModalClose={onModalClose}
      />
    </Modal>
  );
}

export default SelectRegionModal;
