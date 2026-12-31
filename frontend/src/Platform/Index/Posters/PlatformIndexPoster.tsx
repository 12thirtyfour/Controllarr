import React, { useCallback, useState } from 'react';
import CommandNames from 'Commands/CommandNames';
import { useExecuteCommand } from 'Commands/useCommands';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import MonitorToggleButton from 'Components/MonitorToggleButton';
import PlatformTagList from 'Components/PlatformTagList';
import { icons } from 'Helpers/Props';
import DeletePlatformModal from 'Platform/Delete/DeletePlatformModal';
import EditPlatformModal from 'Platform/Edit/EditPlatformModal';
import PlatformIndexProgressBar from 'Platform/Index/ProgressBar/PlatformIndexProgressBar';
import PlatformIndexPosterSelect from 'Platform/Index/Select/PlatformIndexPosterSelect';
import { Statistics } from 'Platform/Platform';
import { usePlatformPosterOptions } from 'Platform/platformOptionsStore';
import PlatformPoster from 'Platform/PlatformPoster';
import { useToggleSeriesMonitored } from 'Platform/usePlatform';
import { usePlatformRetroAchievementsMastery } from 'Platform/useRetroAchievementsSummary';
import { useUiSettingsValues } from 'Settings/UI/useUiSettings';
import translate from 'Utilities/String/translate';
import usePlatformIndexItem from '../usePlatformIndexItem';
import PlatformIndexPosterInfo from './PlatformIndexPosterInfo';
import styles from './PlatformIndexPoster.module.css';

interface PlatformIndexPosterProps {
  platformId: number;
  sortKey: string;
  isSelectMode: boolean;
  posterWidth: number;
  posterHeight: number;
}

function PlatformIndexPoster(props: PlatformIndexPosterProps) {
  const { platformId, sortKey, isSelectMode, posterWidth, posterHeight } =
    props;

  const { series, isRefreshingSeries, isSearchingSeries } =
    usePlatformIndexItem(platformId);

  const {
    detailedProgressBar,
    showTitle,
    showMonitored,
    showTags,
    showSearchAction,
  } = usePlatformPosterOptions();

  const { showRelativeDates, shortDateFormat, longDateFormat, timeFormat } =
    useUiSettingsValues();

  const executeCommand = useExecuteCommand();
  const { toggleSeriesMonitored, isTogglingSeriesMonitored } =
    useToggleSeriesMonitored(platformId);

  const onMonitorPress = useCallback(() => {
    toggleSeriesMonitored({ monitored: !series?.monitored });
  }, [series?.monitored, toggleSeriesMonitored]);
  const [hasPosterError, setHasPosterError] = useState(false);
  const [isEditPlatformModalOpen, setIsEditPlatformModalOpen] = useState(false);
  const [isDeletePlatformModalOpen, setIsDeletePlatformModalOpen] =
    useState(false);

  const onRefreshPress = useCallback(() => {
    executeCommand({
      name: CommandNames.RefreshPlatform,
      platformIds: [platformId],
    });
  }, [platformId, executeCommand]);

  const onSearchPress = useCallback(() => {
    executeCommand({
      name: CommandNames.PlatformSearch,
      platformId,
    });
  }, [platformId, executeCommand]);

  const onPosterLoadError = useCallback(() => {
    setHasPosterError(true);
  }, [setHasPosterError]);

  const onPosterLoad = useCallback(() => {
    setHasPosterError(false);
  }, [setHasPosterError]);

  const onEditPlatformPress = useCallback(() => {
    setIsEditPlatformModalOpen(true);
  }, [setIsEditPlatformModalOpen]);

  const onEditPlatformModalClose = useCallback(() => {
    setIsEditPlatformModalOpen(false);
  }, [setIsEditPlatformModalOpen]);

  const onDeletePlatformPress = useCallback(() => {
    setIsEditPlatformModalOpen(false);
    setIsDeletePlatformModalOpen(true);
  }, [setIsDeletePlatformModalOpen]);

  const onDeletePlatformModalClose = useCallback(() => {
    setIsDeletePlatformModalOpen(false);
  }, [setIsDeletePlatformModalOpen]);

  const raMastery = usePlatformRetroAchievementsMastery(
    series?.title ?? '',
    series?.titleSlug ?? ''
  );

  if (!series) {
    return null;
  }

  const {
    title,
    monitored,
    status,
    path,
    titleSlug,
    originalLanguage,
    added,
    statistics = {} as Statistics,
    images,
    ratings,
    tags,
  } = series;

  const {
    seasonCount = 0,
    gameCount = 0,
    romFileCount = 0,
    totalGameCount = 0,
    sizeOnDisk = 0,
  } = statistics;

  const link = `/platforms/${titleSlug}`;

  const elementStyle = {
    width: `${posterWidth}px`,
    height: `${posterHeight}px`,
  };

  const monitoredLabel = monitored
    ? translate('Monitored')
    : translate('Unmonitored');

  return (
    <div className={styles.content}>
      <div className={styles.posterContainer} title={title}>
        {isSelectMode ? (
          <PlatformIndexPosterSelect
            platformId={platformId}
            titleSlug={titleSlug}
          />
        ) : null}

        <div className={styles.controls}>
          <MonitorToggleButton
            className={styles.action}
            monitored={monitored}
            isSaving={isTogglingSeriesMonitored}
            onPress={onMonitorPress}
          />
          <SpinnerIconButton
            className={styles.action}
            name={icons.REFRESH}
            title={translate('RefreshPlatform')}
            isSpinning={isRefreshingSeries}
            tabIndex={-1}
            onPress={onRefreshPress}
          />

          {showSearchAction ? (
            <SpinnerIconButton
              className={styles.action}
              name={icons.SEARCH}
              title={translate('SearchForMonitoredGames')}
              isSpinning={isSearchingSeries}
              tabIndex={-1}
              onPress={onSearchPress}
            />
          ) : null}

          <IconButton
            className={styles.action}
            name={icons.EDIT}
            title={translate('EditPlatform')}
            aria-label={translate('EditPlatform')}
            tabIndex={-1}
            onPress={onEditPlatformPress}
          />
        </div>

        <Link className={styles.link} style={elementStyle} to={link}>
          <PlatformPoster
            style={elementStyle}
            images={images}
            size={250}
            lazy={false}
            overflow={true}
            title={title}
            onError={onPosterLoadError}
            onLoad={onPosterLoad}
          />

          {hasPosterError ? (
            <div className={styles.overlayTitle}>{title}</div>
          ) : null}
        </Link>
      </div>

      <PlatformIndexProgressBar
        platformId={platformId}
        monitored={monitored}
        status={status}
        gameCount={gameCount}
        romFileCount={romFileCount}
        totalGameCount={totalGameCount}
        width={posterWidth}
        detailedProgressBar={detailedProgressBar}
        isStandalone={false}
      />

      {showTitle ? (
        <div className={styles.title} title={title}>
          {title}
          {raMastery ? (
            <span
              title={`RetroAchievements: ${raMastery.earned}/${raMastery.total} achievements • ${raMastery.masteredGames}/${raMastery.totalGames} games mastered`}
            >
              {' '}
              ({raMastery.percent}% RA)
            </span>
          ) : null}
        </div>
      ) : null}

      {showMonitored ? (
        <div className={styles.meta}>
          <Link
            className={styles.monitoredLink}
            title={
              monitored
                ? translate('ToggleMonitoredToUnmonitored')
                : translate('ToggleUnmonitoredToMonitored')
            }
            onPress={onMonitorPress}
          >
            {monitoredLabel}
          </Link>
        </div>
      ) : null}

      {showTags && tags.length ? (
        <div className={styles.tags}>
          <div className={styles.tagsList}>
            <PlatformTagList tags={tags} />
          </div>
        </div>
      ) : null}

      <PlatformIndexPosterInfo
        originalLanguage={originalLanguage}
        added={added}
        seasonCount={seasonCount}
        sizeOnDisk={sizeOnDisk}
        path={path}
        showRelativeDates={showRelativeDates}
        sortKey={sortKey}
        shortDateFormat={shortDateFormat}
        longDateFormat={longDateFormat}
        timeFormat={timeFormat}
        tags={tags}
        showTags={showTags}
        ratings={ratings}
      />

      <EditPlatformModal
        isOpen={isEditPlatformModalOpen}
        platformId={platformId}
        onModalClose={onEditPlatformModalClose}
        onDeletePlatformPress={onDeletePlatformPress}
      />

      <DeletePlatformModal
        isOpen={isDeletePlatformModalOpen}
        platformId={platformId}
        onModalClose={onDeletePlatformModalClose}
      />
    </div>
  );
}

export default PlatformIndexPoster;
