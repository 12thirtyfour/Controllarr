import classNames from 'classnames';
import React, { SyntheticEvent, useCallback } from 'react';
import { useSelect } from 'App/Select/SelectContext';
import Icon from 'Components/Icon';
import Link from 'Components/Link/Link';
import { icons } from 'Helpers/Props';
import styles from './PlatformIndexPosterSelect.module.css';

interface PlatformIndexPosterSelectProps {
  platformId: number;
  titleSlug: string;
}

function PlatformIndexPosterSelect({
  platformId,
  titleSlug,
}: PlatformIndexPosterSelectProps) {
  const { toggleSelected, useIsSelected } = useSelect();
  const isSelected = useIsSelected(platformId);

  const onSelectPress = useCallback(
    (event: SyntheticEvent<HTMLElement, PointerEvent>) => {
      if (event.nativeEvent.ctrlKey || event.nativeEvent.metaKey) {
        window.open(
          `${window.Controllarr.urlBase}/platforms/${titleSlug}`,
          '_blank'
        );
        return;
      }

      const shiftKey = event.nativeEvent.shiftKey;

      toggleSelected({
        id: platformId,
        isSelected: !isSelected,
        shiftKey,
      });
    },
    [platformId, titleSlug, isSelected, toggleSelected]
  );

  return (
    <Link className={styles.checkButton} onPress={onSelectPress}>
      <span className={styles.checkContainer}>
        <Icon
          className={classNames(
            styles.icon,
            isSelected ? styles.selected : styles.unselected
          )}
          name={isSelected ? icons.CHECK_CIRCLE : icons.CIRCLE}
          size={20}
        />
      </span>
    </Link>
  );
}

export default PlatformIndexPosterSelect;
