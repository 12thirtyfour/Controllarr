import React, { useCallback, useState } from 'react';
import ProtocolLabel from 'Activity/Queue/ProtocolLabel';
import IconButton from 'Components/Link/IconButton';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import DownloadProtocol from 'DownloadClient/DownloadProtocol';
import gameEntities from 'Game/gameEntities';
import GameLanguages from 'Game/GameLanguages';
import GameTitleLink from 'Game/GameTitleLink';
import useGame from 'Game/useGame';
import { icons } from 'Helpers/Props';
import Language from 'Language/Language';
import PlatformTitleLink from 'Platform/PlatformTitleLink';
import { useSinglePlatform } from 'Platform/usePlatform';
import { QualityModel } from 'Quality/Quality';
import { HistoryData, HistoryEventType } from 'typings/History';
import translate from 'Utilities/String/translate';
import HistoryDetailsModal from './Details/HistoryDetailsModal';
import HistoryEventTypeCell from './HistoryEventTypeCell';
import styles from './HistoryRow.module.css';

interface HistoryRowProps {
  id: number;
  gameId: number;
  platformId: number;
  languages: Language[];
  quality: QualityModel;
  qualityCutoffNotMet: boolean;
  eventType: HistoryEventType;
  sourceTitle: string;
  date: string;
  data: HistoryData;
  downloadId?: string;
  isMarkingAsFailed?: boolean;
  markAsFailedError?: object;
  columns: Column[];
}

function getHistoryProtocol(data: HistoryData): DownloadProtocol | null {
  if ('protocol' in data && data.protocol) {
    const raw = data.protocol.toLowerCase();

    if (raw === '1' || raw === 'usenet') {
      return 'usenet';
    }

    if (raw === '2' || raw === 'torrent') {
      return 'torrent';
    }

    if (raw === '3' || raw === 'http') {
      return 'http';
    }

    return 'unknown';
  }

  const client =
    ('downloadClient' in data && data.downloadClient) ||
    ('downloadClientName' in data && data.downloadClientName) ||
    '';

  if (client) {
    const lowerClient = client.toLowerCase();

    if (
      lowerClient.includes('internetarchive') ||
      lowerClient.includes('internet archive') ||
      lowerClient.includes('mega') ||
      lowerClient.includes('romhack') ||
      lowerClient.includes('github') ||
      lowerClient.includes('patch')
    ) {
      return 'http';
    }

    if (lowerClient.includes('sabnzbd') || lowerClient.includes('nzbget')) {
      return 'usenet';
    }

    return 'torrent';
  }

  return null;
}

function HistoryRow(props: HistoryRowProps) {
  const {
    id,
    gameId,
    platformId,
    languages,
    eventType,
    sourceTitle,
    date,
    data,
    downloadId,
    columns,
  } = props;

  const platform = useSinglePlatform(platformId);
  const game = useGame(gameId, 'games');

  const [isDetailsModalOpen, setIsDetailsModalOpen] = useState(false);

  const handleDetailsPress = useCallback(() => {
    setIsDetailsModalOpen(true);
  }, [setIsDetailsModalOpen]);

  const handleDetailsModalClose = useCallback(() => {
    setIsDetailsModalOpen(false);
  }, [setIsDetailsModalOpen]);

  if (!platform || !game) {
    return null;
  }

  return (
    <TableRow>
      {columns.map((column) => {
        const { name, isVisible } = column;

        if (!isVisible) {
          return null;
        }

        if (name === 'eventType') {
          return (
            <HistoryEventTypeCell
              key={name}
              eventType={eventType}
              data={data}
            />
          );
        }

        if (name === 'platforms.sortTitle') {
          return (
            <TableRowCell key={name}>
              <PlatformTitleLink
                titleSlug={platform.titleSlug}
                title={platform.title}
              />
            </TableRowCell>
          );
        }

        if (name === 'game') {
          return null;
        }

        if (name === 'games.title') {
          return (
            <TableRowCell key={name}>
              <GameTitleLink
                gameId={gameId}
                gameEntity={gameEntities.EPISODES}
                platformId={platform.id}
                gameTitle={game.title}
                showOpenSeriesButton={true}
              />
            </TableRowCell>
          );
        }

        if (name === 'languages') {
          return (
            <TableRowCell key={name}>
              <GameLanguages languages={languages} />
            </TableRowCell>
          );
        }

        if (name === 'protocol') {
          const protocol = getHistoryProtocol(data);
          const downloadClient =
            ('downloadClientName' in data && data.downloadClientName) ||
            ('downloadClient' in data && data.downloadClient) ||
            undefined;
          const indexer =
            'indexer' in data && data.indexer ? data.indexer : undefined;
          const downloadUrl =
            ('nzbInfoUrl' in data && data.nzbInfoUrl) ||
            ('downloadUrl' in data && data.downloadUrl) ||
            undefined;

          return (
            <TableRowCell key={name}>
              {protocol ? (
                <ProtocolLabel
                  protocol={protocol}
                  showSourceName={true}
                  downloadClient={downloadClient}
                  indexer={indexer}
                  downloadUrl={downloadUrl}
                />
              ) : null}
            </TableRowCell>
          );
        }

        if (name === 'date') {
          return <RelativeDateCell key={name} date={date} />;
        }

        if (name === 'downloadClient') {
          const downloadClientName =
            'downloadClientName' in data ? data.downloadClientName : null;
          const downloadClient =
            'downloadClient' in data ? data.downloadClient : null;

          return (
            <TableRowCell key={name} className={styles.downloadClient}>
              {downloadClientName ?? downloadClient ?? ''}
            </TableRowCell>
          );
        }

        if (name === 'indexer') {
          return (
            <TableRowCell key={name} className={styles.indexer}>
              {'indexer' in data ? data.indexer : ''}
            </TableRowCell>
          );
        }

        if (name === 'releaseGroup') {
          return (
            <TableRowCell key={name} className={styles.releaseGroup}>
              {'releaseGroup' in data ? data.releaseGroup : ''}
            </TableRowCell>
          );
        }

        if (name === 'sourceTitle') {
          return <TableRowCell key={name}>{sourceTitle}</TableRowCell>;
        }

        if (name === 'details') {
          return (
            <TableRowCell key={name} className={styles.details}>
              <IconButton
                name={icons.INFO}
                aria-label={translate('Details')}
                onPress={handleDetailsPress}
              />
            </TableRowCell>
          );
        }

        return null;
      })}

      <HistoryDetailsModal
        id={id}
        isOpen={isDetailsModalOpen}
        eventType={eventType}
        sourceTitle={sourceTitle}
        data={data}
        downloadId={downloadId}
        onModalClose={handleDetailsModalClose}
      />
    </TableRow>
  );
}

export default HistoryRow;
