import React from 'react';
import Modal from 'Components/Modal/Modal';
import { sizes } from 'Helpers/Props';
import RegionInteractiveSearchModalContent, {
  RegionInteractiveSearchModalContentProps,
} from './RegionInteractiveSearchModalContent';

interface RegionInteractiveSearchModalProps
  extends RegionInteractiveSearchModalContentProps {
  isOpen: boolean;
}

function RegionInteractiveSearchModal(
  props: RegionInteractiveSearchModalProps
) {
  const { isOpen, gameCount, platformId, regionNumber, onModalClose } = props;

  return (
    <Modal
      isOpen={isOpen}
      size={sizes.EXTRA_EXTRA_LARGE}
      closeOnBackgroundClick={false}
      onModalClose={onModalClose}
    >
      <RegionInteractiveSearchModalContent
        gameCount={gameCount}
        platformId={platformId}
        regionNumber={regionNumber}
        onModalClose={onModalClose}
      />
    </Modal>
  );
}

export default RegionInteractiveSearchModal;
