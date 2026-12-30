import React, { useRef } from 'react';
import Button from 'Components/Link/Button';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { scrollDirections } from 'Helpers/Props';
import InteractiveSearch from 'InteractiveSearch/InteractiveSearch';
import { useClearReleasesOnUnmount } from 'InteractiveSearch/useReleases';
import formatSeason from 'Region/formatRegion';
import translate from 'Utilities/String/translate';
import styles from './RegionInteractiveSearchModalContent.module.css';

export interface RegionInteractiveSearchModalContentProps {
  gameCount: number;
  platformId: number;
  regionNumber?: number | null;
  onModalClose(): void;
}

function RegionInteractiveSearchModalContent({
  gameCount,
  platformId,
  regionNumber,
  onModalClose,
}: RegionInteractiveSearchModalContentProps) {
  useClearReleasesOnUnmount(
    regionNumber == null ? { platformId } : { platformId, regionNumber }
  );
  const modalBodyRef = useRef<HTMLDivElement>(null);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {regionNumber == null
          ? translate('InteractiveSearchModalHeader')
          : translate('InteractiveSearchModalHeaderRegion', {
              season: formatSeason(regionNumber) as string,
            })}
      </ModalHeader>

      <ModalBody ref={modalBodyRef} scrollDirection={scrollDirections.BOTH}>
        <InteractiveSearch
          type="season"
          searchPayload={
            regionNumber == null ? { platformId } : { platformId, regionNumber }
          }
          scrollerRef={modalBodyRef}
        />
      </ModalBody>

      <ModalFooter className={styles.modalFooter}>
        <div>
          {regionNumber == null
            ? `${gameCount} ${translate('Games')}`
            : translate('GamesInRegion', {
                gameCount,
              })}
        </div>

        <Button onPress={onModalClose}>{translate('Close')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

export default RegionInteractiveSearchModalContent;
