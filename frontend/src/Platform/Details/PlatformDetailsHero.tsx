import React, { useCallback, useEffect, useState } from 'react';
import HeartRating from 'Components/HeartRating';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import MetadataAttribution from 'Components/MetadataAttribution';
import Popover from 'Components/Tooltip/Popover';
import Tooltip from 'Components/Tooltip/Tooltip';
import { icons, kinds, sizes, tooltipPositions } from 'Helpers/Props';
import Platform, { AlternateTitle, Statistics } from 'Platform/Platform';
import PlatformGenres from 'Platform/PlatformGenres';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import PlatformAlternateTitles from './PlatformAlternateTitles';
import PlatformDetailsLinks from './PlatformDetailsLinks';
import PlatformDetailsPath from './PlatformDetailsPath';
import {
  getConsoleArtUrl,
  getFanartUrl,
  getRunningYears,
  normalizeContentUrl,
} from './platformDetailsUtils';
import PlatformProgressLabel from './PlatformProgressLabel';
import PlatformTags from './PlatformTags';
import styles from './PlatformDetails.module.css';

export interface AdjacentPlatformLink {
  title: string;
  titleSlug: string;
}

interface PlatformDetailsHeroProps {
  platformId: number;
  platform: Platform;
  alternateTitles: AlternateTitle[];
  previousPlatform?: AdjacentPlatformLink;
  nextPlatform?: AdjacentPlatformLink;
  monitored: boolean;
  isTogglingMonitored: boolean;
  isRaSupported: boolean;
  onMonitorToggle: () => void;
  onRetroAchievementsPress: () => void;
}

function PlatformDetailsHero({
  platformId,
  platform,
  alternateTitles,
  previousPlatform,
  nextPlatform,
  monitored,
  isTogglingMonitored,
  isRaSupported,
  onMonitorToggle,
  onRetroAchievementsPress,
}: PlatformDetailsHeroProps) {
  const [consoleArtStage, setConsoleArtStage] = useState(0);

  useEffect(() => {
    setConsoleArtStage(0);
  }, [platformId, platform.titleSlug]);

  const handleConsoleArtError = useCallback(() => {
    setConsoleArtStage((stage) => stage + 1);
  }, []);

  const {
    catalogId,
    title,
    titleSlug,
    ratings,
    path,
    pendingPath,
    statistics = {} as Statistics,
    images,
    genres,
    tags,
    year,
    collectionStrategy,
    revisionPreference,
    pinnedVersion,
    verificationDatabases,
    verificationMethods,
  } = platform;

  const {
    gameCount = 0,
    romFileCount = 0,
    totalGameCount = 0,
    sizeOnDisk = 0,
  } = statistics;

  const runningYears = getRunningYears(year);

  let romFilesCountMessage = translate('PlatformDetailsNoRomFiles');

  if (romFileCount === 1) {
    romFilesCountMessage = translate('PlatformDetailsOneRomFile');
  } else if (romFileCount > 1) {
    romFilesCountMessage = translate('PlatformDetailsCountRomFiles', {
      romFileCount,
    });
  }

  const fanartUrl = getFanartUrl(images);
  const primaryConsoleArtUrl = getConsoleArtUrl(images, titleSlug);
  const slugFallbackConsoleArtUrl = titleSlug
    ? normalizeContentUrl(
        `/Content/Images/Consoles/${titleSlug.toLowerCase()}.png`
      )
    : undefined;

  let consoleArtUrl = primaryConsoleArtUrl;

  if (consoleArtStage === 1) {
    consoleArtUrl =
      slugFallbackConsoleArtUrl &&
      slugFallbackConsoleArtUrl !== primaryConsoleArtUrl
        ? slugFallbackConsoleArtUrl
        : undefined;
  } else if (consoleArtStage >= 2) {
    consoleArtUrl = undefined;
  }

  let collectionStrategyLabel = '1G1R';

  if (
    collectionStrategy === 1 ||
    String(collectionStrategy) === 'preservationist'
  ) {
    collectionStrategyLabel = 'Completionist';
  } else if (
    collectionStrategy === 2 ||
    String(collectionStrategy) === 'oneGamePerRegionPerConsole'
  ) {
    collectionStrategyLabel = '1G1R Multi-Region';
  }

  let revisionPreferenceLabel = ' (Latest Rev)';

  if (pinnedVersion) {
    revisionPreferenceLabel = ` (Pinned: ${pinnedVersion})`;
  } else if (collectionStrategyLabel === 'Completionist') {
    revisionPreferenceLabel = '';
  } else if (
    revisionPreference === 1 ||
    String(revisionPreference) === 'initialRelease'
  ) {
    revisionPreferenceLabel = ' (Original Release)';
  }

  return (
    <div className={styles.header}>
      <div
        className={styles.backdrop}
        style={fanartUrl ? { backgroundImage: `url(${fanartUrl})` } : undefined}
      >
        {consoleArtUrl ? (
          <img
            className={styles.consoleArtBackground}
            src={consoleArtUrl}
            alt=""
            aria-hidden="true"
            onError={handleConsoleArtError}
          />
        ) : null}

        <div className={styles.backdropOverlay} />
      </div>

      <div className={styles.headerContent}>
        <div className={styles.info}>
          <div className={styles.titleRow}>
            <div className={styles.titleContainer}>
              <div className={styles.title}>{title}</div>

              {alternateTitles.length ? (
                <div className={styles.alternateTitlesIconContainer}>
                  <Popover
                    anchor={<Icon name={icons.ALTERNATE_TITLES} size={18} />}
                    title={translate('AlternateTitles')}
                    body={
                      <PlatformAlternateTitles
                        alternateTitles={alternateTitles}
                      />
                    }
                    position={tooltipPositions.BOTTOM}
                  />
                </div>
              ) : null}
            </div>

            <div className={styles.seriesNavigationButtons}>
              {previousPlatform ? (
                <IconButton
                  className={styles.seriesNavigationButton}
                  name={icons.ARROW_LEFT}
                  size={24}
                  title={translate('PlatformDetailsGoTo', {
                    title: previousPlatform.title,
                  })}
                  aria-label={translate('PlatformDetailsGoTo', {
                    title: previousPlatform.title,
                  })}
                  to={`/platforms/${previousPlatform.titleSlug}`}
                />
              ) : null}

              {nextPlatform ? (
                <IconButton
                  className={styles.seriesNavigationButton}
                  name={icons.ARROW_RIGHT}
                  size={24}
                  title={translate('PlatformDetailsGoTo', {
                    title: nextPlatform.title,
                  })}
                  aria-label={translate('PlatformDetailsGoTo', {
                    title: nextPlatform.title,
                  })}
                  to={`/platforms/${nextPlatform.titleSlug}`}
                />
              ) : null}
            </div>
          </div>

          <div className={styles.details}>
            {ratings.value ? (
              <HeartRating
                rating={ratings.value}
                votes={ratings.votes}
                iconSize={14}
              />
            ) : null}

            {genres.length ? (
              <PlatformGenres className={styles.genres} genres={genres} />
            ) : null}

            {runningYears ? <span>{runningYears}</span> : null}
          </div>

          <div className={styles.detailsChips}>
            <div className={styles.chipsRow}>
              <Link
                className={styles.monitoredToggle}
                isDisabled={isTogglingMonitored}
                aria-pressed={monitored}
                onPress={onMonitorToggle}
              >
                <Label
                  className={styles.detailsLabel}
                  size={sizes.LARGE}
                  icon={icons.MONITORED}
                  iconFilled={monitored}
                  interactive={true}
                >
                  <span className={styles.monitoredText}>
                    {monitored
                      ? translate('Monitored')
                      : translate('Unmonitored')}
                  </span>
                </Label>
              </Link>

              <Tooltip
                anchor={
                  <Label
                    className={styles.detailsLabel}
                    size={sizes.LARGE}
                    icon={icons.EXTERNAL_LINK}
                    interactive={true}
                  >
                    <span className={styles.links}>{translate('Links')}</span>
                  </Label>
                }
                contentRole="dialog"
                tooltip={
                  <PlatformDetailsLinks
                    catalogId={catalogId}
                    platformTitleOrSlug={titleSlug || title}
                  />
                }
                kind={kinds.DEFAULT}
                position={tooltipPositions.BOTTOM}
              />

              {tags.length ? (
                <Tooltip
                  anchor={
                    <Label
                      className={styles.detailsLabel}
                      size={sizes.LARGE}
                      icon={icons.TAGS}
                      interactive={true}
                    >
                      <span className={styles.tags}>{translate('Tags')}</span>
                    </Label>
                  }
                  tooltip={<PlatformTags platformId={platformId} />}
                  kind={kinds.DEFAULT}
                  position={tooltipPositions.BOTTOM}
                />
              ) : null}
            </div>

            <div className={styles.chipsRow}>
              <PlatformProgressLabel
                className={styles.seriesProgressLabel}
                platformId={platformId}
                monitored={monitored}
                gameCount={gameCount}
                romFileCount={romFileCount}
                totalGameCount={totalGameCount}
              />

              <Tooltip
                accessibleLabel={translate('SizeOnDisk')}
                anchor={
                  <Label
                    className={styles.detailsLabel}
                    size={sizes.LARGE}
                    icon={icons.DRIVE}
                  >
                    <span className={styles.sizeOnDisk}>
                      {formatBytes(sizeOnDisk)}
                    </span>
                  </Label>
                }
                tooltip={<span>{romFilesCountMessage}</span>}
                kind={kinds.DEFAULT}
                position={tooltipPositions.BOTTOM}
              />

              {isRaSupported ? (
                <Link onPress={onRetroAchievementsPress}>
                  <Label
                    className={styles.detailsLabel}
                    title={translate('RetroAchievements')}
                    size={sizes.LARGE}
                    icon={icons.SCORE}
                    interactive={true}
                  >
                    <span>RA Ready</span>
                  </Label>
                </Link>
              ) : null}

              <Label
                className={styles.detailsLabel}
                title={translate('Collection Strategy')}
                size={sizes.LARGE}
                icon={icons.ORGANIZE}
              >
                <span>
                  {collectionStrategyLabel}
                  {revisionPreferenceLabel}
                </span>
              </Label>
            </div>
          </div>

          <div className={styles.heroFooter}>
            <PlatformDetailsPath path={path} pendingPath={pendingPath} />

            <MetadataAttribution
              verificationDatabases={verificationDatabases}
              verificationMethods={verificationMethods}
            />
          </div>
        </div>
      </div>
    </div>
  );
}

export default PlatformDetailsHero;
