import { useQueryClient } from '@tanstack/react-query';
import classNames from 'classnames';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import ProgressBar from 'Components/ProgressBar';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import Game from 'Game/Game';
import useGame, { GameEntity } from 'Game/useGame';
import { icons, kinds, sizes } from 'Helpers/Props';
import { Kind } from 'Helpers/Props/kinds';
import {
  getGameAchievementSummary,
  useRetroAchievementsLibraryVersion,
} from 'Platform/Details/gameAchievementsHelper';
import Series from 'Platform/Platform';
import { useSingleSeries } from 'Platform/usePlatform';
import { useRomFile } from 'RomFile/RomFileProvider';
import { useDeleteRomFile } from 'RomFile/useRomFiles';
import translate from 'Utilities/String/translate';
import RomFileRow from './RomFileRow';
import {
  buildGameAssetUrl,
  useGameMediaMetadata,
} from './useGameMediaMetadata';
import styles from './GameSummary.module.css';

const COLUMNS: Column[] = [
  {
    name: 'path',
    label: () => translate('Path'),
    isSortable: false,
    isVisible: true,
  },
  {
    name: 'verification',
    label: 'Verification',
    isSortable: false,
    isVisible: true,
  },
  {
    name: 'size',
    label: () => translate('Size'),
    isSortable: false,
    isVisible: true,
  },
  {
    name: 'languages',
    label: () => translate('Languages'),
    isSortable: false,
    isVisible: true,
  },
  {
    name: 'actions',
    label: '',
    isSortable: false,
    isVisible: true,
  },
];

interface RomFileVerificationFields {
  crc32?: string | null;
  md5?: string | null;
  sha1?: string | null;
  datVerified?: boolean;
  isVerified?: boolean;
  verified?: boolean;
  verificationStatus?: string | null;
  datName?: string | null;
}

interface GameSummaryProps {
  platformId: number;
  gameId: number;
  gameEntity: GameEntity;
  romFileId?: number;
}

interface LightboxImageState {
  src: string;
  caption: string;
}

function formatGameRating(rawRating?: string | null): string | null {
  if (!rawRating) {
    return null;
  }

  const trimmed = rawRating.trim();
  const parsed = Number(trimmed);

  if (!Number.isNaN(parsed) && parsed > 0 && parsed <= 1) {
    return `${Math.round(parsed * 100)}%`;
  }

  return trimmed;
}

function GameSummary({
  platformId,
  gameId,
  gameEntity,
  romFileId,
}: GameSummaryProps) {
  const queryClient = useQueryClient();
  const series = useSingleSeries(platformId) as Series;
  const platformTitle = series?.title;

  const {
    title = '',
    regionNumber = 1,
    releaseDate,
    releaseDateUtc,
    finaleType,
    overview,
  } = useGame(gameId, gameEntity) as Game;

  const { data: mediaMetadata } = useGameMediaMetadata(gameId);

  const [boxArtMode, setBoxArtMode] = useState<'2d' | '3d'>('2d');
  const [failedAssets, setFailedAssets] = useState<Record<string, boolean>>({});
  const [lightboxImage, setLightboxImage] = useState<LightboxImageState | null>(
    null
  );

  useEffect(() => {
    setBoxArtMode('2d');
    setFailedAssets({});
    setLightboxImage(null);
  }, [gameId]);

  useEffect(() => {
    if (!lightboxImage) {
      return;
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setLightboxImage(null);
      }
    };

    window.addEventListener('keydown', handleKeyDown);

    return () => {
      window.removeEventListener('keydown', handleKeyDown);
    };
  }, [lightboxImage]);

  const markAssetFailed = useCallback((assetKey: string) => {
    setFailedAssets((prev) =>
      prev[assetKey] ? prev : { ...prev, [assetKey]: true }
    );
  }, []);

  const box2dSrc = failedAssets.box2d
    ? undefined
    : buildGameAssetUrl(mediaMetadata?.box2dUrl);
  const box3dSrc = failedAssets.box3d
    ? undefined
    : buildGameAssetUrl(mediaMetadata?.box3dUrl);
  const marqueeSrc = failedAssets.marquee
    ? undefined
    : buildGameAssetUrl(mediaMetadata?.marqueeUrl);
  const screenshotSrc = failedAssets.screenshots
    ? undefined
    : buildGameAssetUrl(mediaMetadata?.screenshotUrl);
  const titleScreenSrc = failedAssets.titlescreens
    ? undefined
    : buildGameAssetUrl(mediaMetadata?.titleScreenUrl);
  const videoSrc = failedAssets.videos
    ? undefined
    : buildGameAssetUrl(mediaMetadata?.videoUrl);
  const manualSrc = buildGameAssetUrl(mediaMetadata?.manualUrl);

  const hasBothBoxArts = Boolean(box2dSrc && box3dSrc);
  let activeBoxArtKey: 'box2d' | 'box3d' = 'box3d';

  if (boxArtMode === '3d' && box3dSrc) {
    activeBoxArtKey = 'box3d';
  } else if (box2dSrc) {
    activeBoxArtKey = 'box2d';
  }

  const activeBoxArtSrc =
    boxArtMode === '3d' && box3dSrc ? box3dSrc : box2dSrc ?? box3dSrc;
  const hasGalleryAssets = Boolean(screenshotSrc || titleScreenSrc || videoSrc);

  const romFile = useRomFile(romFileId) as
    | (ReturnType<typeof useRomFile> & RomFileVerificationFields)
    | undefined;
  const {
    path,
    size,
    languages,
    crc32,
    md5,
    sha1,
    datVerified,
    isVerified,
    verified,
    verificationStatus,
    datName,
  } = romFile ?? {};

  const hasRomFile = Boolean(romFileId && path);
  const playNowUrl = hasRomFile
    ? `/webplayer?gameId=${gameId}&romFileId=${romFileId}`
    : undefined;
  const romPatcherUrl = hasRomFile
    ? `/rom-patcher?platformId=${platformId}&romFileId=${romFileId}`
    : undefined;

  const { deleteRomFile } = useDeleteRomFile(romFileId!, gameEntity);

  const handleDeleteRomFile = useCallback(() => {
    deleteRomFile();
  }, [deleteRomFile]);

  const handleEnlargeBoxArt = useCallback(() => {
    if (activeBoxArtSrc) {
      setLightboxImage({
        src: activeBoxArtSrc,
        caption: `${title} (${
          activeBoxArtKey === 'box3d' ? '3D Box Art' : '2D Box Art'
        })`,
      });
    }
  }, [activeBoxArtKey, activeBoxArtSrc, title]);

  const handleBoxArtError = useCallback(() => {
    markAssetFailed(activeBoxArtKey);
  }, [activeBoxArtKey, markAssetFailed]);

  const handleSelect2dBoxArt = useCallback(() => {
    setBoxArtMode('2d');
  }, []);

  const handleSelect3dBoxArt = useCallback(() => {
    setBoxArtMode('3d');
  }, []);

  const handleMarqueeError = useCallback(() => {
    markAssetFailed('marquee');
  }, [markAssetFailed]);

  const handleEnlargeScreenshot = useCallback(() => {
    if (screenshotSrc) {
      setLightboxImage({
        src: screenshotSrc,
        caption: `${title} — In-Game Screenshot`,
      });
    }
  }, [screenshotSrc, title]);

  const handleScreenshotError = useCallback(() => {
    markAssetFailed('screenshots');
  }, [markAssetFailed]);

  const handleEnlargeTitleScreen = useCallback(() => {
    if (titleScreenSrc) {
      setLightboxImage({
        src: titleScreenSrc,
        caption: `${title} — Title Screen`,
      });
    }
  }, [title, titleScreenSrc]);

  const handleTitleScreenError = useCallback(() => {
    markAssetFailed('titlescreens');
  }, [markAssetFailed]);

  const handleVideoError = useCallback(() => {
    markAssetFailed('videos');
  }, [markAssetFailed]);

  const handleLightboxOverlayClick = useCallback((e: React.MouseEvent) => {
    e.stopPropagation();
    setLightboxImage(null);
  }, []);

  const handleLightboxContentClick = useCallback((e: React.MouseEvent) => {
    e.stopPropagation();
  }, []);

  const handleCloseLightbox = useCallback(() => {
    setLightboxImage(null);
  }, []);

  useEffect(() => {
    if (romFileId && !path) {
      queryClient.invalidateQueries({ queryKey: ['/romfile'] });
    }
  }, [romFileId, path, queryClient]);

  const raLibraryVersion = useRetroAchievementsLibraryVersion(platformTitle);

  const achievementSummary = useMemo(
    () =>
      getGameAchievementSummary(
        title,
        regionNumber,
        raLibraryVersion,
        platformTitle
      ),
    [title, regionNumber, raLibraryVersion, platformTitle]
  );

  const resolvedOverview = overview || mediaMetadata?.description;
  const resolvedReleaseDate =
    releaseDateUtc && Number(releaseDateUtc.slice(0, 4)) >= 1970
      ? releaseDate ?? releaseDateUtc.slice(0, 10)
      : mediaMetadata?.releaseDate || translate('Unknown');
  const developer = mediaMetadata?.developer;
  const publisher = mediaMetadata?.publisher;
  const isSameDevAndPub =
    Boolean(developer) &&
    Boolean(publisher) &&
    developer!.toLowerCase() === publisher!.toLowerCase();
  const formattedRating = formatGameRating(mediaMetadata?.rating);

  let achievementTierLabel = (
    <Label outline={true} size={sizes.MEDIUM}>
      ◇ Achievements Available (0 Earned)
    </Label>
  );

  if (achievementSummary.tier === 'mastered') {
    achievementTierLabel = (
      <Label kind={kinds.WARNING} size={sizes.MEDIUM}>
        👑 Mastered (100% Hardcore)
      </Label>
    );
  } else if (achievementSummary.tier === 'gold') {
    achievementTierLabel = (
      <Label kind={kinds.WARNING} size={sizes.MEDIUM}>
        🥇 Hardcore Progress ({achievementSummary.hardcoreUnlocked} /{' '}
        {achievementSummary.total})
      </Label>
    );
  } else if (achievementSummary.tier === 'silver') {
    achievementTierLabel = (
      <Label kind={kinds.INFO} size={sizes.MEDIUM}>
        🥈 Softcore Progress ({achievementSummary.unlocked} /{' '}
        {achievementSummary.total})
      </Label>
    );
  }

  return (
    <div>
      <div
        className={classNames(
          styles.hero,
          activeBoxArtSrc && styles.heroWithArt
        )}
      >
        {activeBoxArtSrc ? (
          <div className={styles.boxArtColumn}>
            <button
              type="button"
              className={styles.boxArtButton}
              title="Click to enlarge box art"
              onClick={handleEnlargeBoxArt}
            >
              <img
                src={activeBoxArtSrc}
                alt={`${title} box art`}
                className={styles.boxArtImage}
                onError={handleBoxArtError}
              />
            </button>

            {hasBothBoxArts ? (
              <div className={styles.boxArtToggle}>
                <button
                  type="button"
                  className={classNames(
                    styles.boxArtToggleButton,
                    boxArtMode === '2d' && styles.boxArtToggleActive
                  )}
                  onClick={handleSelect2dBoxArt}
                >
                  2D
                </button>
                <button
                  type="button"
                  className={classNames(
                    styles.boxArtToggleButton,
                    boxArtMode === '3d' && styles.boxArtToggleActive
                  )}
                  onClick={handleSelect3dBoxArt}
                >
                  3D
                </button>
              </div>
            ) : null}
          </div>
        ) : null}

        <div className={styles.heroDetails}>
          {marqueeSrc ? (
            <div className={styles.marqueeWrapper}>
              <img
                src={marqueeSrc}
                alt={`${title} logo`}
                className={styles.marqueeImage}
                onError={handleMarqueeError}
              />
            </div>
          ) : null}

          <div className={styles.meta}>
            <div className={styles.metaItem}>
              <span className={styles.metaLabel}>
                {translate('ReleaseDate')}
              </span>

              <div className={styles.metaValue}>{resolvedReleaseDate}</div>
            </div>

            <div className={styles.metaItem}>
              <span className={styles.metaLabel}>Version / Type</span>

              <Label outline={true} size={sizes.MEDIUM}>
                {finaleType || 'Retail (v1.0)'}
              </Label>
            </div>

            {isSameDevAndPub ? (
              <div className={styles.metaItem}>
                <span className={styles.metaLabel}>Developer / Publisher</span>

                <div className={styles.metaValue}>{developer}</div>
              </div>
            ) : (
              <>
                {developer ? (
                  <div className={styles.metaItem}>
                    <span className={styles.metaLabel}>Developer</span>

                    <div className={styles.metaValue}>{developer}</div>
                  </div>
                ) : null}

                {publisher ? (
                  <div className={styles.metaItem}>
                    <span className={styles.metaLabel}>Publisher</span>

                    <div className={styles.metaValue}>{publisher}</div>
                  </div>
                ) : null}
              </>
            )}

            {mediaMetadata?.genre ? (
              <div className={styles.metaItem}>
                <span className={styles.metaLabel}>Genre</span>

                <Label outline={true} size={sizes.MEDIUM}>
                  {mediaMetadata.genre}
                </Label>
              </div>
            ) : null}

            {mediaMetadata?.players ? (
              <div className={styles.metaItem}>
                <span className={styles.metaLabel}>Players</span>

                <div className={styles.metaValue}>{mediaMetadata.players}</div>
              </div>
            ) : null}

            {formattedRating ? (
              <div className={styles.metaItem}>
                <span className={styles.metaLabel}>Rating</span>

                <Label kind={kinds.INFO} size={sizes.MEDIUM}>
                  {formattedRating}
                </Label>
              </div>
            ) : null}
          </div>

          <div className={styles.overview}>
            {resolvedOverview || translate('NoGameOverview')}
          </div>

          {hasRomFile || manualSrc ? (
            <div className={styles.actionsRow}>
              {playNowUrl ? (
                <Button to={playNowUrl} kind={kinds.PRIMARY} size={sizes.SMALL}>
                  <Icon name={icons.PLAY} /> Play Now
                </Button>
              ) : null}

              {romPatcherUrl ? (
                <Button to={romPatcherUrl} size={sizes.SMALL}>
                  <Icon name={icons.EDIT} /> Open in ROM Patcher
                </Button>
              ) : null}

              {manualSrc ? (
                <Button
                  to={manualSrc}
                  target="_blank"
                  rel="noopener noreferrer"
                  noRouter={true}
                  size={sizes.SMALL}
                >
                  <Icon name={icons.EXTERNAL_LINK} /> View Manual (PDF)
                </Button>
              ) : null}
            </div>
          ) : null}
        </div>
      </div>

      {hasGalleryAssets ? (
        <div className={styles.mediaSection}>
          <div className={styles.mediaSectionTitle}>Media</div>

          <div className={styles.mediaGrid}>
            {screenshotSrc ? (
              <div className={styles.mediaCard}>
                <button
                  type="button"
                  className={styles.mediaCardButton}
                  title="Click to enlarge screenshot"
                  onClick={handleEnlargeScreenshot}
                >
                  <img
                    src={screenshotSrc}
                    alt={`${title} screenshot`}
                    className={styles.mediaThumb}
                    onError={handleScreenshotError}
                  />
                </button>
                <div className={styles.mediaCaption}>In-Game Screenshot</div>
              </div>
            ) : null}

            {titleScreenSrc ? (
              <div className={styles.mediaCard}>
                <button
                  type="button"
                  className={styles.mediaCardButton}
                  title="Click to enlarge title screen"
                  onClick={handleEnlargeTitleScreen}
                >
                  <img
                    src={titleScreenSrc}
                    alt={`${title} title screen`}
                    className={styles.mediaThumb}
                    onError={handleTitleScreenError}
                  />
                </button>
                <div className={styles.mediaCaption}>Title Screen</div>
              </div>
            ) : null}

            {videoSrc ? (
              <div className={styles.mediaCard}>
                <video
                  src={videoSrc}
                  poster={screenshotSrc || titleScreenSrc}
                  controls={true}
                  preload="metadata"
                  className={styles.mediaVideo}
                  onError={handleVideoError}
                />
                <div className={styles.mediaCaption}>Video Preview</div>
              </div>
            ) : null}
          </div>
        </div>
      ) : null}

      {achievementSummary.tier === 'none' ? null : (
        <div className={styles.achievementsSection}>
          <div className={styles.achievementsHeader}>
            <span className={styles.achievementsTitle}>
              RetroAchievements ({achievementSummary.unlocked} /{' '}
              {achievementSummary.total} Unlocked)
            </span>

            {achievementTierLabel}
          </div>

          <ProgressBar
            progress={achievementSummary.masteryPercentage}
            kind={achievementSummary.isMastered ? kinds.WARNING : kinds.PRIMARY}
            size={sizes.MEDIUM}
            showText={true}
            text={`${achievementSummary.unlocked} / ${achievementSummary.total} (${achievementSummary.masteryPercentage}%)`}
          />

          <div className={styles.badgeGrid}>
            {achievementSummary.badges.map((badge) => {
              const isUnlocked = badge.unlocked || badge.hardcoreUnlocked;
              let badgePrefix = '◇ ';
              let badgeKind: Kind = kinds.DEFAULT;

              if (badge.hardcoreUnlocked) {
                badgePrefix = '🥇 ';
                badgeKind = kinds.WARNING;
              } else if (isUnlocked) {
                badgePrefix = '🥈 ';
                badgeKind = kinds.SUCCESS;
              }

              return (
                <div
                  key={badge.id}
                  className={classNames(
                    styles.badgeCard,
                    isUnlocked && styles.badgeCardUnlocked,
                    badge.hardcoreUnlocked && styles.badgeCardHardcore
                  )}
                >
                  <div className={styles.badgeTop}>
                    <span className={styles.badgeName}>
                      {badgePrefix}
                      {badge.title}
                    </span>
                    <Label kind={badgeKind} size={sizes.SMALL}>
                      {badge.points} pts
                    </Label>
                  </div>
                  <div className={styles.badgeDesc}>{badge.description}</div>
                </div>
              );
            })}
          </div>
        </div>
      )}

      {path ? (
        <Table columns={COLUMNS}>
          <TableBody>
            <RomFileRow
              gameId={gameId}
              platformId={platformId}
              romFileId={romFileId}
              path={path}
              size={size!}
              languages={languages!}
              crc32={crc32}
              md5={md5}
              sha1={sha1}
              datVerified={datVerified ?? isVerified ?? verified}
              verificationStatus={verificationStatus}
              datName={datName}
              columns={COLUMNS}
              onDeleteRomFile={handleDeleteRomFile}
            />
          </TableBody>
        </Table>
      ) : null}

      {lightboxImage ? (
        <div
          className={styles.lightboxOverlay}
          role="dialog"
          aria-modal="true"
          onClick={handleLightboxOverlayClick}
        >
          <div
            className={styles.lightboxContent}
            onClick={handleLightboxContentClick}
          >
            <img
              src={lightboxImage.src}
              alt={lightboxImage.caption}
              className={styles.lightboxImage}
            />
            <div className={styles.lightboxFooter}>
              <span>{lightboxImage.caption}</span>
              <Button size={sizes.SMALL} onPress={handleCloseLightbox}>
                {translate('Close')}
              </Button>
            </div>
          </div>
        </div>
      ) : null}
    </div>
  );
}

export default GameSummary;
