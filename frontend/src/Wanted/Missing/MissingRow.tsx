import React, { useCallback } from 'react';
import { useSelect } from 'App/Select/SelectContext';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableSelectCell from 'Components/Table/Cells/TableSelectCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import Game from 'Game/Game';
import GameSearchCell from 'Game/GameSearchCell';
import GameStatus from 'Game/GameStatus';
import GameTitleLink from 'Game/GameTitleLink';
import PlatformTitleLink from 'Platform/PlatformTitleLink';
import { useSinglePlatform } from 'Platform/usePlatform';
import formatRegion from 'Region/formatRegion';
import { SelectStateInputProps } from 'typings/props';
import styles from './MissingRow.module.css';

interface MissingRowProps {
  id: number;
  platformId: number;
  romFileId?: number;
  regionNumber: number;
  gameNumber: number;
  absoluteGameNumber?: number;
  sceneSeasonNumber?: number;
  sceneGameNumber?: number;
  sceneAbsoluteGameNumber?: number;
  releaseDate?: string;
  releaseDateUtc?: string;
  lastSearchTime?: string;
  title: string;
  columns: Column[];
}

function MissingRow({
  id,
  platformId,
  romFileId = 0,
  regionNumber,
  releaseDate,
  releaseDateUtc,
  lastSearchTime,
  title,
  columns,
}: MissingRowProps) {
  const platform = useSinglePlatform(platformId);
  const { toggleSelected, useIsSelected } = useSelect<Game>();
  const isSelected = useIsSelected(id);

  const handleSelectedChange = useCallback(
    ({ id, value, shiftKey = false }: SelectStateInputProps) => {
      toggleSelected({
        id,
        isSelected: value,
        shiftKey,
      });
    },
    [toggleSelected]
  );

  if (!platform) {
    return null;
  }

  return (
    <TableRow>
      <TableSelectCell
        id={id}
        isSelected={isSelected}
        onSelectedChange={handleSelectedChange}
      />

      {columns.map((column) => {
        const { name, isVisible } = column;

        if (!isVisible) {
          return null;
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

        if (name === 'regionNumber') {
          return (
            <TableRowCell key={name}>
              {formatRegion(regionNumber, true)}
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
                gameId={id}
                platformId={platform.id}
                gameEntity="wanted.missing"
                gameTitle={title}
                showOpenSeriesButton={true}
              />
            </TableRowCell>
          );
        }

        if (name === 'games.releaseDateUtc') {
          return (
            <RelativeDateCell
              key={name}
              date={releaseDateUtc}
              releaseDate={releaseDate}
            />
          );
        }

        if (name === 'games.lastSearchTime') {
          return (
            <RelativeDateCell
              key={name}
              date={lastSearchTime}
              includeSeconds={true}
            />
          );
        }

        if (name === 'status') {
          return (
            <TableRowCell key={name} className={styles.status}>
              <GameStatus
                gameId={id}
                romFileId={romFileId}
                gameEntity="wanted.missing"
              />
            </TableRowCell>
          );
        }

        if (name === 'actions') {
          return (
            <GameSearchCell
              key={name}
              gameId={id}
              platformId={platform.id}
              gameTitle={title}
              gameEntity="wanted.missing"
              showOpenSeriesButton={true}
            />
          );
        }

        return null;
      })}
    </TableRow>
  );
}

export default MissingRow;
