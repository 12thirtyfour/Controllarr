import classNames from 'classnames';
import React, { useCallback, useState } from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import Game from 'Game/Game';
import GameDetailsModal from 'Game/GameDetailsModal';
import {
  buildGameAssetUrl,
  useGameMediaMetadata,
} from 'Game/Summary/useGameMediaMetadata';
import { icons, kinds, sizes } from 'Helpers/Props';
import styles from './GameGridCard.module.css';

interface GameGridCardProps {
  game: Game;
  platformId: number;
  versionLabel: string;
}

function GameGridCard({ game, platformId, versionLabel }: GameGridCardProps) {
  const [isDetailsModalOpen, setIsDetailsModalOpen] = useState(false);
  const [artFailed, setArtFailed] = useState(false);

  const { data: mediaMetadata } = useGameMediaMetadata(game.id);

  const boxArtUrl = artFailed
    ? undefined
    : buildGameAssetUrl(mediaMetadata?.box2dUrl ?? mediaMetadata?.box3dUrl);

  const isOwned = Boolean(game.hasFile || game.romFileId);

  const handleOpenDetails = useCallback(() => {
    setIsDetailsModalOpen(true);
  }, []);

  const handleCloseDetails = useCallback(() => {
    setIsDetailsModalOpen(false);
  }, []);

  const handleArtError = useCallback(() => {
    setArtFailed(true);
  }, []);

  return (
    <>
      <button
        type="button"
        className={classNames(styles.card, isOwned && styles.cardOwned)}
        title={game.title}
        onClick={handleOpenDetails}
      >
        <div className={styles.artContainer}>
          {boxArtUrl ? (
            <img
              src={boxArtUrl}
              alt={`${game.title} box art`}
              className={styles.boxArt}
              loading="lazy"
              onError={handleArtError}
            />
          ) : (
            <div className={styles.artPlaceholder}>
              <Icon name={icons.POSTER} size={28} />
            </div>
          )}

          <div className={styles.badgeOverlay}>
            <Label
              kind={isOwned ? kinds.SUCCESS : kinds.DEFAULT}
              size={sizes.SMALL}
            >
              {isOwned ? 'Owned' : 'Missing'}
            </Label>
          </div>
        </div>

        <div className={styles.cardBody}>
          <div className={styles.cardTitle}>{game.title}</div>
          <div className={styles.cardMeta}>{versionLabel}</div>
        </div>
      </button>

      <GameDetailsModal
        isOpen={isDetailsModalOpen}
        gameId={game.id}
        platformId={platformId}
        gameEntity="games"
        gameTitle={game.title}
        showOpenSeriesButton={false}
        onModalClose={handleCloseDetails}
      />
    </>
  );
}

export default GameGridCard;
