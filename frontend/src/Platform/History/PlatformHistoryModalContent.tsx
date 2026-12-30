import React from 'react';
import usePlatformHistory from 'Activity/History/usePlatformHistory';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import formatSeason from 'Region/formatRegion';
import translate from 'Utilities/String/translate';
import PlatformHistoryRow from './PlatformHistoryRow';
import styles from './PlatformHistoryModalContent.module.css';

const columns: Column[] = [
  {
    name: 'eventType',
    label: '',
    isVisible: true,
  },
  {
    name: 'game',
    label: () => translate('Game'),
    isVisible: true,
  },
  {
    name: 'sourceTitle',
    label: () => translate('SourceTitle'),
    isVisible: true,
  },
  {
    name: 'languages',
    label: () => translate('Languages'),
    isVisible: true,
  },
  {
    name: 'date',
    label: () => translate('Date'),
    isVisible: true,
  },
  {
    name: 'actions',
    label: '',
    isVisible: true,
  },
];

export interface PlatformHistoryModalContentProps {
  platformId: number;
  regionNumber?: number;
  onModalClose: () => void;
}

function PlatformHistoryModalContent({
  platformId,
  regionNumber,
  onModalClose,
}: PlatformHistoryModalContentProps) {
  const { isFetching, isFetched, error, data } = usePlatformHistory(
    platformId,
    regionNumber
  );

  const fullSeries = regionNumber == null;
  const hasItems = !!data.length;

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {regionNumber == null
          ? translate('History')
          : translate('HistoryModalHeaderRegion', {
              season: formatSeason(regionNumber)!,
            })}
      </ModalHeader>

      <ModalBody>
        {isFetching && !isFetched ? <LoadingIndicator /> : null}

        {!isFetching && !!error ? (
          <p className={styles.error}>{translate('HistoryLoadError')}</p>
        ) : null}

        {isFetched && !hasItems && !error ? (
          <div>{translate('NoHistory')}</div>
        ) : null}

        {isFetched && hasItems && !error ? (
          <Table columns={columns}>
            <TableBody>
              {data.map((item) => {
                return (
                  <PlatformHistoryRow
                    key={item.id}
                    fullSeries={fullSeries}
                    {...item}
                  />
                );
              })}
            </TableBody>
          </Table>
        ) : null}
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Close')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

export default PlatformHistoryModalContent;
