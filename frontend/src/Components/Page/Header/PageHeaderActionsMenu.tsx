import React, { useCallback, useState } from 'react';
import Icon from 'Components/Icon';
import Menu from 'Components/Menu/Menu';
import MenuButton from 'Components/Menu/MenuButton';
import MenuContent from 'Components/Menu/MenuContent';
import MenuItem from 'Components/Menu/MenuItem';
import MenuItemSeparator from 'Components/Menu/MenuItemSeparator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import { align, icons, kinds } from 'Helpers/Props';
import { useSystemStatusData } from 'System/Status/useSystemStatus';
import { useRestart, useShutdown } from 'System/useSystem';
import translate from 'Utilities/String/translate';
import styles from './PageHeaderActionsMenu.module.css';

interface PageHeaderActionsMenuProps {
  onKeyboardShortcutsPress(): void;
}

function PageHeaderActionsMenu(props: PageHeaderActionsMenuProps) {
  const { onKeyboardShortcutsPress } = props;

  const { authentication, isContainerized } = useSystemStatusData();
  const { mutate: restart } = useRestart();
  const { mutate: shutdown } = useShutdown();

  const [isRestartConfirmOpen, setIsRestartConfirmOpen] = useState(false);
  const [isShutdownConfirmOpen, setIsShutdownConfirmOpen] = useState(false);

  const showSignOut = authentication === 'forms' || authentication === 'oidc';

  const handleRestartPress = useCallback(() => {
    setIsRestartConfirmOpen(true);
  }, []);

  const handleConfirmRestart = useCallback(() => {
    setIsRestartConfirmOpen(false);
    restart();
  }, [restart]);

  const handleCancelRestart = useCallback(() => {
    setIsRestartConfirmOpen(false);
  }, []);

  const handleShutdownPress = useCallback(() => {
    setIsShutdownConfirmOpen(true);
  }, []);

  const handleConfirmShutdown = useCallback(() => {
    setIsShutdownConfirmOpen(false);
    shutdown();
  }, [shutdown]);

  const handleCancelShutdown = useCallback(() => {
    setIsShutdownConfirmOpen(false);
  }, []);

  return (
    <div>
      <Menu alignMenu={align.RIGHT}>
        <MenuButton className={styles.menuButton} aria-label="Menu Button">
          <Icon
            name={icons.INTERACTIVE}
            title={translate('Menu')}
            titleWrapperClassName={styles.menuButtonIcon}
          />
        </MenuButton>

        <MenuContent>
          <MenuItem onPress={onKeyboardShortcutsPress}>
            <Icon className={styles.itemIcon} name={icons.KEYBOARD} />
            {translate('KeyboardShortcuts')}
          </MenuItem>

          <MenuItemSeparator />

          <MenuItem onPress={handleRestartPress}>
            <Icon className={styles.itemIcon} name={icons.RESTART} />
            {translate('Restart')}
          </MenuItem>

          {isContainerized ? null : (
            <MenuItem onPress={handleShutdownPress}>
              <Icon
                className={styles.itemIcon}
                name={icons.SHUTDOWN}
                kind={kinds.DANGER}
              />
              {translate('Shutdown')}
            </MenuItem>
          )}

          {showSignOut ? (
            <>
              <MenuItemSeparator />

              <MenuItem
                to={`${window.Controllarr.urlBase}/logout`}
                noRouter={true}
              >
                <Icon className={styles.itemIcon} name={icons.LOGOUT} />
                {translate('Logout')}
              </MenuItem>
            </>
          ) : null}
        </MenuContent>
      </Menu>

      <ConfirmModal
        isOpen={isRestartConfirmOpen}
        kind={kinds.WARNING}
        title={translate('Restart')}
        message={translate('RestartControllarrMessageText')}
        confirmLabel={translate('Restart')}
        onConfirm={handleConfirmRestart}
        onCancel={handleCancelRestart}
      />

      <ConfirmModal
        isOpen={isShutdownConfirmOpen}
        kind={kinds.DANGER}
        title={translate('Shutdown')}
        message={translate('ShutdownControllarrMessageText')}
        confirmLabel={translate('Shutdown')}
        onConfirm={handleConfirmShutdown}
        onCancel={handleCancelShutdown}
      />
    </div>
  );
}

export default PageHeaderActionsMenu;
