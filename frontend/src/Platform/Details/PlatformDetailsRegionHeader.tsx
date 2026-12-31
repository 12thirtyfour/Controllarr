import React from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import Menu from 'Components/Menu/Menu';
import MenuButton from 'Components/Menu/MenuButton';
import MenuContent from 'Components/Menu/MenuContent';
import MenuItem from 'Components/Menu/MenuItem';
import MonitorToggleButton from 'Components/MonitorToggleButton';
import SpinnerIcon from 'Components/SpinnerIcon';
import Popover from 'Components/Tooltip/Popover';
import { align, icons, tooltipPositions } from 'Helpers/Props';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import RegionInfo from './RegionInfo';
import RegionProgressLabel from './RegionProgressLabel';
import styles from './PlatformDetailsRegion.module.css';

interface PlatformDetailsRegionHeaderProps {
  platformId: number;
  regionNumber: number;
  regionTitle: string;
  title?: string;
  monitored: boolean;
  platformMonitored: boolean;
  isTogglingRegionMonitored: boolean;
  isExpanded?: boolean;
  isSmallScreen: boolean;
  isSearching: boolean;
  gameCount: number;
  romFileCount: number;
  totalGameCount: number;
  monitoredGameCount: number;
  hasMonitoredGames: boolean;
  sizeOnDisk: number;
  onMonitorRegionPress: (value: boolean) => void;
  onExpandPress: () => void;
  onSearchPress: () => void;
  onInteractiveSearchPress: () => void;
  onOrganizePress: () => void;
  onManageGamesPress: () => void;
  onHistoryPress: () => void;
}

function PlatformDetailsRegionHeader({
  platformId,
  regionNumber,
  regionTitle,
  title,
  monitored,
  platformMonitored,
  isTogglingRegionMonitored,
  isExpanded,
  isSmallScreen,
  isSearching,
  gameCount,
  romFileCount,
  totalGameCount,
  monitoredGameCount,
  hasMonitoredGames,
  sizeOnDisk,
  onMonitorRegionPress,
  onExpandPress,
  onSearchPress,
  onInteractiveSearchPress,
  onOrganizePress,
  onManageGamesPress,
  onHistoryPress,
}: PlatformDetailsRegionHeaderProps) {
  const showSubtitle =
    Boolean(title) &&
    title!.trim().toLowerCase() !== regionTitle.trim().toLowerCase() &&
    !regionTitle.toLowerCase().includes(title!.trim().toLowerCase()) &&
    !title!.trim().toLowerCase().includes(regionTitle.trim().toLowerCase());

  return (
    <div className={styles.header}>
      <div className={styles.left}>
        <MonitorToggleButton
          monitored={monitored}
          isDisabled={false}
          isSaving={isTogglingRegionMonitored}
          size={24}
          onPress={onMonitorRegionPress}
        />

        <div className={styles.seasonInfo}>
          <div className={styles.seasonNumber}>{regionTitle}</div>
          {showSubtitle ? (
            <div className={styles.seasonTitle} title={title}>
              {title}
            </div>
          ) : null}
        </div>

        <div className={styles.seasonStats}>
          <Popover
            className={styles.gameCountTooltip}
            canFlip={true}
            anchor={
              <RegionProgressLabel
                className={styles.seasonStatsLabel}
                platformId={platformId}
                regionNumber={regionNumber}
                monitored={monitored}
                gameCount={gameCount}
                romFileCount={romFileCount}
                totalGameCount={totalGameCount}
              />
            }
            title={translate('RegionInformation')}
            body={
              <div>
                <RegionInfo
                  totalGameCount={totalGameCount}
                  monitoredGameCount={monitoredGameCount}
                  romFileCount={romFileCount}
                  sizeOnDisk={sizeOnDisk}
                />
              </div>
            }
            position={tooltipPositions.BOTTOM}
          />

          {sizeOnDisk ? (
            <Label
              className={styles.seasonStatsLabel}
              kind="default"
              size="large"
            >
              {formatBytes(sizeOnDisk)}
            </Label>
          ) : null}
        </div>
      </div>

      <Link className={styles.expandButton} onPress={onExpandPress}>
        <Icon
          className={styles.expandButtonIcon}
          name={isExpanded ? icons.COLLAPSE : icons.EXPAND}
          title={isExpanded ? translate('HideGames') : translate('ShowGames')}
          size={24}
        />
        {isSmallScreen ? null : <span>&nbsp;</span>}
      </Link>

      {isSmallScreen ? (
        <Menu
          className={styles.actionsMenu}
          alignMenu={align.RIGHT}
          enforceMaxHeight={false}
        >
          <MenuButton className={styles.actionsMenuButton}>
            <Icon name={icons.ACTIONS} size={22} />
          </MenuButton>

          <MenuContent className={styles.actionsMenuContent}>
            <MenuItem
              isDisabled={
                isSearching || !hasMonitoredGames || !platformMonitored
              }
              onPress={onSearchPress}
            >
              <SpinnerIcon
                className={styles.actionMenuIcon}
                name={icons.SEARCH}
                isSpinning={isSearching}
              />

              {translate('Search')}
            </MenuItem>

            <MenuItem
              isDisabled={!totalGameCount}
              onPress={onInteractiveSearchPress}
            >
              <Icon
                className={styles.actionMenuIcon}
                name={icons.INTERACTIVE}
              />

              {translate('InteractiveSearch')}
            </MenuItem>

            <MenuItem isDisabled={!romFileCount} onPress={onOrganizePress}>
              <Icon className={styles.actionMenuIcon} name={icons.ORGANIZE} />

              {translate('PreviewRename')}
            </MenuItem>

            <MenuItem isDisabled={!romFileCount} onPress={onManageGamesPress}>
              <Icon
                className={styles.actionMenuIcon}
                name={icons.EPISODE_FILE}
              />

              {translate('ManageGames')}
            </MenuItem>

            <MenuItem isDisabled={!totalGameCount} onPress={onHistoryPress}>
              <Icon className={styles.actionMenuIcon} name={icons.HISTORY} />

              {translate('History')}
            </MenuItem>
          </MenuContent>
        </Menu>
      ) : (
        <div className={styles.actions}>
          <SpinnerIconButton
            className={styles.actionButton}
            name={icons.SEARCH}
            title={
              hasMonitoredGames && platformMonitored
                ? translate('SearchForMonitoredGamesRegion')
                : translate('NoMonitoredGamesRegion')
            }
            size={20}
            isSpinning={isSearching}
            isDisabled={isSearching || !hasMonitoredGames || !platformMonitored}
            onPress={onSearchPress}
          />

          <IconButton
            className={styles.actionButton}
            name={icons.INTERACTIVE}
            title={translate('InteractiveSearchRegion')}
            aria-label={translate('InteractiveSearchRegion')}
            size={20}
            isDisabled={!totalGameCount}
            onPress={onInteractiveSearchPress}
          />

          <IconButton
            className={styles.actionButton}
            name={icons.ORGANIZE}
            title={translate('PreviewRenameRegion')}
            aria-label={translate('PreviewRenameRegion')}
            size={20}
            isDisabled={!romFileCount}
            onPress={onOrganizePress}
          />

          <IconButton
            className={styles.actionButton}
            name={icons.EPISODE_FILE}
            title={translate('ManageGamesRegion')}
            aria-label={translate('ManageGamesRegion')}
            size={20}
            isDisabled={!romFileCount}
            onPress={onManageGamesPress}
          />

          <IconButton
            className={styles.actionButton}
            name={icons.HISTORY}
            title={translate('HistoryRegion')}
            aria-label={translate('HistoryRegion')}
            size={20}
            isDisabled={!totalGameCount}
            onPress={onHistoryPress}
          />
        </div>
      )}
    </div>
  );
}

export default PlatformDetailsRegionHeader;
