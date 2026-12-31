import classNames from 'classnames';
import React, { useCallback, useState } from 'react';
import { useSelect } from 'App/Select/SelectContext';
import CommandNames from 'Commands/CommandNames';
import { useExecuteCommand } from 'Commands/useCommands';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import PlatformTagList from 'Components/PlatformTagList';
import RelativeDateCell from 'Components/Table/Cells/RelativeDateCell';
import VirtualTableRowCell from 'Components/Table/Cells/VirtualTableRowCell';
import VirtualTableSelectCell from 'Components/Table/Cells/VirtualTableSelectCell';
import Column from 'Components/Table/Column';
import { icons } from 'Helpers/Props';
import DeletePlatformModal from 'Platform/Delete/DeletePlatformModal';
import EditPlatformModal from 'Platform/Edit/EditPlatformModal';
import { Statistics } from 'Platform/Platform';
import PlatformBanner from 'Platform/PlatformBanner';
import SeriesMovePending from 'Platform/PlatformMovePending';
import { usePlatformTableOptions } from 'Platform/platformOptionsStore';
import PlatformTitleLink from 'Platform/PlatformTitleLink';
import { usePlatformRetroAchievementsMastery } from 'Platform/useRetroAchievementsSummary';
import { SelectStateInputProps } from 'typings/props';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import PlatformIndexProgressBar from '../ProgressBar/PlatformIndexProgressBar';
import usePlatformIndexItem from '../usePlatformIndexItem';
import hasGrowableColumns from './hasGrowableColumns';
import PlatformStatusCell from './PlatformStatusCell';
import styles from './PlatformIndexRow.module.css';

function formatCollectionStrategy(value: string | number | undefined): string {
  if (value === undefined || value === null || value === '') {
    return '';
  }

  const normalized = String(value).toLowerCase();

  if (
    normalized === '0' ||
    normalized === '1g1r' ||
    normalized === 'onegamerom' ||
    normalized === 'onegameonerom'
  ) {
    return '1G1R';
  }

  if (normalized === '1' || normalized === 'preservationist') {
    return 'Preservationist';
  }

  return String(value);
}

interface PlatformIndexRowProps {
  platformId: number;
  sortKey: string;
  columns: Column[];
  isSelectMode: boolean;
}

function PlatformIndexRow(props: PlatformIndexRowProps) {
  const { platformId, columns, isSelectMode } = props;

  const { series, isRefreshingSeries, isSearchingSeries } =
    usePlatformIndexItem(platformId);
  const raMastery = usePlatformRetroAchievementsMastery(
    series?.title,
    series?.titleSlug
  );

  const { showBanners, showSearchAction } = usePlatformTableOptions();

  const executeCommand = useExecuteCommand();
  const [hasBannerError, setHasBannerError] = useState(false);
  const [isEditPlatformModalOpen, setIsEditPlatformModalOpen] = useState(false);
  const [isDeletePlatformModalOpen, setIsDeletePlatformModalOpen] =
    useState(false);
  const { getIsSelected, toggleSelected } = useSelect();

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

  const onBannerLoadError = useCallback(() => {
    setHasBannerError(true);
  }, [setHasBannerError]);

  const onBannerLoad = useCallback(() => {
    setHasBannerError(false);
  }, [setHasBannerError]);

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

  const onSelectedChange = useCallback(
    ({ id, value, shiftKey }: SelectStateInputProps) => {
      toggleSelected({
        id,
        isSelected: value,
        shiftKey,
      });
    },
    [toggleSelected]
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
    pendingPath,
    added,
    statistics = {} as Statistics,
    images,
    collectionStrategy,
    year,
    tags = [],
  } = series;

  const {
    gameCount = 0,
    romFileCount = 0,
    totalGameCount = 0,
    sizeOnDisk = 0,
    romFileQualities = [],
  } = statistics;

  return (
    <>
      {isSelectMode ? (
        <VirtualTableSelectCell
          id={platformId}
          isSelected={getIsSelected(platformId)}
          isDisabled={false}
          onSelectedChange={onSelectedChange}
        />
      ) : null}

      {columns.map((column) => {
        const { name, isVisible } = column;

        if (!isVisible) {
          return null;
        }

        if (name === 'status') {
          return (
            <PlatformStatusCell
              key={name}
              className={styles[name]}
              platformId={platformId}
              monitored={monitored}
              isSelectMode={isSelectMode}
              component={VirtualTableRowCell}
            />
          );
        }

        if (name === 'sortTitle') {
          return (
            <VirtualTableRowCell
              key={name}
              className={classNames(
                styles[name],
                showBanners && styles.banner,
                showBanners && !hasGrowableColumns(columns) && styles.bannerGrow
              )}
            >
              {showBanners ? (
                <Link className={styles.link} to={`/platforms/${titleSlug}`}>
                  <PlatformBanner
                    className={styles.bannerImage}
                    images={images}
                    lazy={false}
                    overflow={true}
                    title={title}
                    onError={onBannerLoadError}
                    onLoad={onBannerLoad}
                  />

                  {hasBannerError ? (
                    <div className={styles.overlayTitle}>{title}</div>
                  ) : null}
                </Link>
              ) : (
                <span>
                  <PlatformTitleLink titleSlug={titleSlug} title={title} />
                  {raMastery ? (
                    <span
                      title={`RetroAchievements: ${raMastery.earned}/${raMastery.total} achievements • ${raMastery.masteredGames}/${raMastery.totalGames} games mastered`}
                    >
                      {' '}
                      ({raMastery.percent}% RA)
                    </span>
                  ) : null}
                </span>
              )}
            </VirtualTableRowCell>
          );
        }

        if (name === 'collectionStrategy') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              {formatCollectionStrategy(collectionStrategy)}
            </VirtualTableRowCell>
          );
        }

        if (name === 'added') {
          return (
            // eslint-disable-next-line @typescript-eslint/ban-ts-comment
            // @ts-ignore ts(2739)
            <RelativeDateCell
              key={name}
              className={styles[name]}
              date={added}
              component={VirtualTableRowCell}
            />
          );
        }

        if (name === 'gameProgress') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              <PlatformIndexProgressBar
                platformId={platformId}
                monitored={monitored}
                status={status}
                gameCount={gameCount}
                romFileCount={romFileCount}
                totalGameCount={totalGameCount}
                width={125}
                detailedProgressBar={true}
                isStandalone={true}
              />
            </VirtualTableRowCell>
          );
        }

        if (name === 'gameCount') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              <span>
                {romFileCount} / {gameCount} / {totalGameCount}
              </span>
            </VirtualTableRowCell>
          );
        }

        if (name === 'year') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              {year > 0 ? year : null}
            </VirtualTableRowCell>
          );
        }

        if (name === 'path') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              {path}

              {pendingPath ? (
                <SeriesMovePending
                  className={styles.movePendingIcon}
                  pendingPath={pendingPath}
                />
              ) : null}
            </VirtualTableRowCell>
          );
        }

        if (name === 'sizeOnDisk') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              {formatBytes(sizeOnDisk)}
            </VirtualTableRowCell>
          );
        }

        if (name === 'averageSizePerGame') {
          const averageSize = romFileCount > 0 ? sizeOnDisk / romFileCount : 0;

          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              {averageSize > 0 ? formatBytes(averageSize) : null}
            </VirtualTableRowCell>
          );
        }

        if (name === 'romFileQualities') {
          const joinedQualities = romFileQualities
            .map((q) => q.name)
            .join(', ');
          const truncatedQualities =
            romFileQualities.length > 3
              ? `${romFileQualities
                  .slice(0, 3)
                  .map((q) => q.name)
                  .join(', ')}...`
              : joinedQualities;

          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              <span title={joinedQualities}>{truncatedQualities}</span>
            </VirtualTableRowCell>
          );
        }

        if (name === 'tags') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              <PlatformTagList tags={tags} />
            </VirtualTableRowCell>
          );
        }

        if (name === 'actions') {
          return (
            <VirtualTableRowCell key={name} className={styles[name]}>
              <SpinnerIconButton
                name={icons.REFRESH}
                title={translate('RefreshPlatform')}
                isSpinning={isRefreshingSeries}
                onPress={onRefreshPress}
              />

              {showSearchAction ? (
                <SpinnerIconButton
                  name={icons.SEARCH}
                  title={translate('SearchForMonitoredGames')}
                  isSpinning={isSearchingSeries}
                  onPress={onSearchPress}
                />
              ) : null}

              <IconButton
                name={icons.EDIT}
                title={translate('EditPlatform')}
                aria-label={translate('EditPlatform')}
                onPress={onEditPlatformPress}
              />
            </VirtualTableRowCell>
          );
        }

        return null;
      })}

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
    </>
  );
}

export default PlatformIndexRow;
