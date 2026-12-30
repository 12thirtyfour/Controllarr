import React, { useMemo } from 'react';
import Button from 'Components/Link/Button';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { Season } from 'Platform/Platform';
import { useSingleSeries } from 'Platform/usePlatform';
import translate from 'Utilities/String/translate';
import SelectRegionRow from './SelectRegionRow';

interface SelectRegionModalContentProps {
  platformId?: number;
  modalTitle: string;
  onSeasonSelect(regionNumber: number): void;
  onModalClose(): void;
}

function SelectRegionModalContent(props: SelectRegionModalContentProps) {
  const { platformId, modalTitle, onSeasonSelect, onModalClose } = props;
  const series = useSingleSeries(platformId);
  const seasons = useMemo<Season[]>(() => {
    return series?.seasons.slice(0).reverse() || [];
  }, [series]);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {translate('SelectRegionModalTitle', { modalTitle })}
      </ModalHeader>

      <ModalBody>
        {seasons.map((item) => {
          return (
            <SelectRegionRow
              key={item.regionNumber}
              regionNumber={item.regionNumber}
              onSeasonSelect={onSeasonSelect}
            />
          );
        })}
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Cancel')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

export default SelectRegionModalContent;
