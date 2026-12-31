import classNames from 'classnames';
import React, { useCallback } from 'react';
import Icon from 'Components/Icon';
import { icons } from 'Helpers/Props';
import { PlatformQuickFilter, PlatformViewMode } from './PlatformDetailsRegion';
import styles from './PlatformDetails.module.css';

const QUICK_FILTER_OPTIONS: [PlatformQuickFilter, string][] = [
  ['all', 'All'],
  ['owned', 'Owned'],
  ['missing', 'Missing'],
  ['verified', 'Verified'],
  ['retroAchievements', 'RetroAchievements'],
  ['retailOnly', 'Retail Only'],
];

interface PlatformFilterBarProps {
  quickSearchQuery: string;
  quickFilter: PlatformQuickFilter;
  viewMode: PlatformViewMode;
  onQuickSearchChange: (event: React.ChangeEvent<HTMLInputElement>) => void;
  onClearQuickSearch: () => void;
  onQuickFilterSelect: (nextFilter: PlatformQuickFilter) => void;
  onViewModeChange: (nextMode: PlatformViewMode) => void;
}

function PlatformFilterBar({
  quickSearchQuery,
  quickFilter,
  viewMode,
  onQuickSearchChange,
  onClearQuickSearch,
  onQuickFilterSelect,
  onViewModeChange,
}: PlatformFilterBarProps) {
  const handleQuickFilterClick = useCallback(
    (event: React.MouseEvent<HTMLButtonElement>) => {
      const filterKey = event.currentTarget.dataset.filter as
        | PlatformQuickFilter
        | undefined;

      if (filterKey) {
        onQuickFilterSelect(filterKey);
      }
    },
    [onQuickFilterSelect]
  );

  const handleTableViewClick = useCallback(() => {
    onViewModeChange('table');
  }, [onViewModeChange]);

  const handleGridViewClick = useCallback(() => {
    onViewModeChange('grid');
  }, [onViewModeChange]);

  return (
    <div className={styles.quickFilterBar}>
      <div className={styles.quickSearchWrapper}>
        <Icon
          className={styles.quickSearchIcon}
          name={icons.SEARCH}
          size={14}
        />
        <input
          type="text"
          className={styles.quickSearchInput}
          placeholder="Filter games by title..."
          aria-label="Filter games by title"
          value={quickSearchQuery}
          onChange={onQuickSearchChange}
        />
        {quickSearchQuery ? (
          <button
            type="button"
            className={styles.quickSearchClear}
            title="Clear search"
            aria-label="Clear search"
            onClick={onClearQuickSearch}
          >
            <Icon name={icons.CLOSE} size={12} />
          </button>
        ) : null}
      </div>

      <div
        className={styles.quickFilterPills}
        role="group"
        aria-label="Quick game filters"
      >
        {QUICK_FILTER_OPTIONS.map(([key, label]) => (
          <button
            key={key}
            type="button"
            className={classNames(
              styles.filterPill,
              quickFilter === key && styles.filterPillActive
            )}
            aria-pressed={quickFilter === key}
            data-filter={key}
            onClick={handleQuickFilterClick}
          >
            {label}
          </button>
        ))}
      </div>

      <div
        className={styles.viewModeToggle}
        role="group"
        aria-label="View mode"
      >
        <button
          type="button"
          className={classNames(
            styles.viewModeButton,
            viewMode === 'table' && styles.viewModeButtonActive
          )}
          title="Table View"
          aria-label="Table View"
          aria-pressed={viewMode === 'table'}
          onClick={handleTableViewClick}
        >
          <Icon name={icons.TABLE} size={14} />
          <span>Table</span>
        </button>
        <button
          type="button"
          className={classNames(
            styles.viewModeButton,
            viewMode === 'grid' && styles.viewModeButtonActive
          )}
          title="Box-Art Grid View"
          aria-label="Box-Art Grid View"
          aria-pressed={viewMode === 'grid'}
          onClick={handleGridViewClick}
        >
          <Icon name={icons.POSTER} size={14} />
          <span>Grid</span>
        </button>
      </div>
    </div>
  );
}

export default PlatformFilterBar;
