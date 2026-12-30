import React from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import Menu from 'Components/Menu/Menu';
import MenuContent from 'Components/Menu/MenuContent';
import MenuItem from 'Components/Menu/MenuItem';
import ToolbarMenuButton from 'Components/Menu/ToolbarMenuButton';
import { OverflowDivider } from 'Components/Page/Toolbar/Overflow';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSeparator from 'Components/Page/Toolbar/PageToolbarSeparator';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import { align, icons, kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './PlatformDetails.module.css';

interface PlatformDetailsToolbarProps {
  monitored: boolean;
  hasGames: boolean;
  hasMonitoredGames: boolean;
  hasRomFiles: boolean;
  isDiscBased: boolean;
  isSearching: boolean;
  isSearchingCollection: boolean;
  isRefreshing: boolean;
  isVerifyingIntegrity: boolean;
  isConvertingCompression: boolean;
  isCompressionEnabled: boolean;
  triageCount: number;
  triageHasCorrupt: boolean;
  allExpanded: boolean;
  allCollapsed: boolean;
  onSearchPress: () => void;
  onSearchCollectionPress: () => void;
  onInteractiveSearchCollectionPress: () => void;
  onRefreshPress: () => void;
  onVerifyIntegrityPress: () => void;
  onConvertCompressionPress: () => void;
  onOrganizePress: () => void;
  onLibraryTriagePress: () => void;
  onManageGamesPress: () => void;
  onHistoryPress: () => void;
  onMonitorOptionsPress: () => void;
  onEditPlatformPress: () => void;
  onDeletePlatformPress: () => void;
  onExpandAllPress: () => void;
}

function PlatformDetailsToolbar({
  monitored,
  hasGames,
  hasMonitoredGames,
  hasRomFiles,
  isDiscBased,
  isSearching,
  isSearchingCollection,
  isRefreshing,
  isVerifyingIntegrity,
  isConvertingCompression,
  isCompressionEnabled,
  triageCount,
  triageHasCorrupt,
  allExpanded,
  allCollapsed,
  onSearchPress,
  onSearchCollectionPress,
  onInteractiveSearchCollectionPress,
  onRefreshPress,
  onVerifyIntegrityPress,
  onConvertCompressionPress,
  onOrganizePress,
  onLibraryTriagePress,
  onManageGamesPress,
  onHistoryPress,
  onMonitorOptionsPress,
  onEditPlatformPress,
  onDeletePlatformPress,
  onExpandAllPress,
}: PlatformDetailsToolbarProps) {
  let expandIcon = icons.EXPAND_INDETERMINATE;

  if (allExpanded) {
    expandIcon = icons.COLLAPSE;
  } else if (allCollapsed) {
    expandIcon = icons.EXPAND;
  }

  return (
    <PageToolbar>
      <ToolbarItem id="search" priority={1} groupId="left-a">
        <Menu alignMenu="left">
          <ToolbarMenuButton
            iconName={icons.SEARCH}
            text={translate('Search')}
            isDisabled={!monitored || !hasGames}
            showIndicator={isSearching || isSearchingCollection}
          />
          <MenuContent>
            <MenuItem
              isDisabled={
                !monitored || !hasMonitoredGames || !hasGames || isSearching
              }
              title={
                hasMonitoredGames ? undefined : translate('NoMonitoredGames')
              }
              onPress={onSearchPress}
            >
              <Icon
                className={styles.actionMenuIcon}
                name={isSearching ? icons.SPINNER : icons.SEARCH}
                isSpinning={isSearching}
                size={14}
              />
              {translate('SearchMonitored')}
            </MenuItem>
            {isDiscBased ? null : (
              <>
                <MenuItem
                  isDisabled={!monitored || !hasGames || isSearchingCollection}
                  title={translate('SearchForCollectionHelpText')}
                  onPress={onSearchCollectionPress}
                >
                  <Icon
                    className={styles.actionMenuIcon}
                    name={isSearchingCollection ? icons.SPINNER : icons.SEARCH}
                    isSpinning={isSearchingCollection}
                    size={14}
                  />
                  {translate('SearchForCollection')}
                </MenuItem>
                <MenuItem
                  isDisabled={!monitored || !hasGames}
                  title={translate('InteractiveSearchForCollectionHelpText')}
                  onPress={onInteractiveSearchCollectionPress}
                >
                  <Icon
                    className={styles.actionMenuIcon}
                    name={icons.INTERACTIVE}
                    size={14}
                  />
                  {translate('InteractiveSearch')}
                </MenuItem>
              </>
            )}
          </MenuContent>
        </Menu>
      </ToolbarItem>

      <ToolbarItem
        id="refresh"
        priority={1}
        groupId="left-a"
        label={translate('RefreshAndScan')}
        iconName={icons.REFRESH}
        spinningName={icons.REFRESH}
        title={translate('RefreshAndScanTooltip')}
        isSpinning={isRefreshing}
        onPress={onRefreshPress}
      />

      <ToolbarItem id="library-tools" priority={2} groupId="left-a">
        <Menu alignMenu={align.LEFT}>
          <ToolbarMenuButton
            iconName={icons.SETTINGS}
            text={
              triageCount > 0
                ? `Library Tools (${triageCount})`
                : 'Library Tools'
            }
            showIndicator={triageCount > 0}
          />
          <MenuContent>
            <MenuItem
              isDisabled={isVerifyingIntegrity}
              onPress={onVerifyIntegrityPress}
            >
              <Icon name={icons.CHECK} size={13} /> Verify Integrity
            </MenuItem>
            <MenuItem
              isDisabled={isConvertingCompression}
              onPress={onConvertCompressionPress}
            >
              <Icon name={icons.BACKUP} size={13} />{' '}
              {isCompressionEnabled ? 'Compress Library' : 'Decompress Library'}
            </MenuItem>
            <MenuItem isDisabled={!hasRomFiles} onPress={onOrganizePress}>
              <Icon name={icons.ORGANIZE} size={13} />{' '}
              {translate('PreviewRename')}
            </MenuItem>
            <MenuItem onPress={onLibraryTriagePress}>
              <Icon name={icons.WARNING} size={13} /> Library Triage
              {triageCount > 0 ? (
                <Label
                  className={styles.triageBadge}
                  kind={triageHasCorrupt ? kinds.DANGER : kinds.WARNING}
                  size={sizes.SMALL}
                >
                  {triageCount}
                </Label>
              ) : null}
            </MenuItem>
          </MenuContent>
        </Menu>
      </ToolbarItem>

      <OverflowDivider groupId="left-a">
        <PageToolbarSeparator />
      </OverflowDivider>

      <ToolbarItem
        id="manage-games"
        priority={1}
        groupId="left-b"
        label={translate('ManageGames')}
        iconName={icons.EPISODE_FILE}
        onPress={onManageGamesPress}
      />

      <ToolbarItem
        id="history"
        priority={1}
        groupId="left-b"
        label={translate('History')}
        iconName={icons.HISTORY}
        isDisabled={!hasGames}
        onPress={onHistoryPress}
      />

      <OverflowDivider groupId="left-b">
        <PageToolbarSeparator />
      </OverflowDivider>

      <ToolbarItem
        id="game-monitoring"
        priority={1}
        groupId="left-c"
        label={translate('GameMonitoring')}
        iconName={icons.MONITORED}
        onPress={onMonitorOptionsPress}
      />

      <ToolbarItem
        id="edit"
        priority={1}
        groupId="left-c"
        label={translate('Edit')}
        iconName={icons.EDIT}
        onPress={onEditPlatformPress}
      />

      <ToolbarItem
        id="delete"
        priority={1}
        groupId="left-c"
        label={translate('Delete')}
        iconName={icons.DELETE}
        onPress={onDeletePlatformPress}
      />

      <PageToolbarSpacer />

      <ToolbarItem
        id="expand-all"
        priority={2}
        groupId="right"
        label={
          allExpanded ? translate('CollapseAll') : translate('ExpandAll')
        }
        iconName={expandIcon}
        onPress={onExpandAllPress}
      />
    </PageToolbar>
  );
}

export default PlatformDetailsToolbar;
