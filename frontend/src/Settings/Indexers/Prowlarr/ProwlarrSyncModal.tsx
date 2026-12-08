import React from 'react';
import Modal from 'Components/Modal/Modal';
import { sizes } from 'Helpers/Props';
import ProwlarrSyncModalContent from './ProwlarrSyncModalContent';

interface ProwlarrSyncModalProps {
  isOpen: boolean;
  onModalClose: () => void;
}

export default function ProwlarrSyncModal({
  isOpen,
  onModalClose,
}: ProwlarrSyncModalProps) {
  return (
    <Modal size={sizes.LARGE} isOpen={isOpen} onModalClose={onModalClose}>
      <ProwlarrSyncModalContent onModalClose={onModalClose} />
    </Modal>
  );
}
