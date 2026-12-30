import React, { useMemo } from 'react';
import ModelBase from 'App/ModelBase';
import Button from 'Components/Link/Button';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import ModalSection from 'Components/ModalSection';
import { kinds } from 'Helpers/Props';
import usePlatform from 'Platform/usePlatform';
import { useDownloadClientsWithIds } from 'Settings/DownloadClients/DownloadClients/useDownloadClients';
import { useIndexersWithIds } from 'Settings/Indexers/useIndexers';
import { useConnectionsWithIds } from 'Settings/Notifications/useConnections';
import translate from 'Utilities/String/translate';
import styles from './TagDetailsModalContent.module.css';

function findMatchingItems<T extends ModelBase>(
  ids: number[],
  items: ReadonlyArray<T>
) {
  return items.filter((s) => {
    return ids.includes(s.id);
  });
}

function useMatchingPlatforms(platformIds: number[]) {
  const { data: allPlatforms = [] } = usePlatform();

  return useMemo(() => {
    const matchingPlatforms = findMatchingItems(platformIds, allPlatforms);

    return matchingPlatforms.sort((platformA, platformB) => {
      const sortTitleA = platformA.sortTitle;
      const sortTitleB = platformB.sortTitle;

      if (sortTitleA > sortTitleB) {
        return 1;
      } else if (sortTitleA < sortTitleB) {
        return -1;
      }

      return 0;
    });
  }, [platformIds, allPlatforms]);
}

export interface TagDetailsModalContentProps {
  label: string;
  isTagUsed: boolean;
  notificationIds: number[];
  indexerIds: number[];
  downloadClientIds: number[];
  platformIds: number[];
  onModalClose: () => void;
  onDeleteTagPress: () => void;
}

function TagDetailsModalContent({
  label,
  isTagUsed,
  notificationIds = [],
  indexerIds = [],
  downloadClientIds = [],
  platformIds = [],
  onModalClose,
  onDeleteTagPress,
}: TagDetailsModalContentProps) {
  const platforms = useMatchingPlatforms(platformIds);
  const notifications = useConnectionsWithIds(notificationIds);
  const indexers = useIndexersWithIds(indexerIds);
  const downloadClients = useDownloadClientsWithIds(downloadClientIds);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{translate('TagDetails', { label })}</ModalHeader>

      <ModalBody>
        {isTagUsed ? null : (
          <div>{translate('TagIsNotUsedAndCanBeDeleted')}</div>
        )}

        {platforms.length ? (
          <ModalSection title={translate('Platforms')}>
            {platforms.map((item) => {
              return <div key={item.id}>{item.title}</div>;
            })}
          </ModalSection>
        ) : null}

        {notifications.length ? (
          <ModalSection title={translate('Connections')}>
            {notifications.map((item) => {
              return <div key={item.id}>{item.name}</div>;
            })}
          </ModalSection>
        ) : null}

        {indexers.length ? (
          <ModalSection title={translate('Indexers')}>
            {indexers.map((item) => {
              return <div key={item.id}>{item.name}</div>;
            })}
          </ModalSection>
        ) : null}

        {downloadClients.length ? (
          <ModalSection title={translate('DownloadClients')}>
            {downloadClients.map((item) => {
              return <div key={item.id}>{item.name}</div>;
            })}
          </ModalSection>
        ) : null}
      </ModalBody>

      <ModalFooter>
        <Button
          className={styles.deleteButton}
          kind={kinds.DANGER}
          title={
            isTagUsed ? translate('TagCannotBeDeletedWhileInUse') : undefined
          }
          isDisabled={isTagUsed}
          onPress={onDeleteTagPress}
        >
          {translate('Delete')}
        </Button>

        <Button onPress={onModalClose}>{translate('Close')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

export default TagDetailsModalContent;
