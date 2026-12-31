import { move } from '@dnd-kit/helpers';
import { DragDropProvider, DragEndEvent, DragOverEvent } from '@dnd-kit/react';
import { useSortable } from '@dnd-kit/react/sortable';
import classNames from 'classnames';
import React, { useCallback, useMemo, useState } from 'react';
import {
  DEFAULT_REGION_ORDER,
  normalizeRegionOrder,
  PLATFORM_REGION_ITEMS,
  PlatformRegionItem,
  setAddPlatformOption,
  useAddPlatformOption,
} from 'AddPlatform/addPlatformOptionsStore';
import FieldSet from 'Components/FieldSet';
import Icon from 'Components/Icon';
import { icons } from 'Helpers/Props';
import styles from './RegionOrderingSection.module.css';

interface SortableRegionRowProps {
  item: PlatformRegionItem;
  index: number;
  isHidden: boolean;
  onToggleHide: (regionId: number, hidden: boolean) => void;
}

function SortableRegionRow({
  item,
  index,
  isHidden,
  onToggleHide,
}: SortableRegionRowProps) {
  const { ref, handleRef, isDragging } = useSortable({
    id: String(item.id),
    index,
  });

  const handleCheckboxChange = useCallback(
    (event: React.ChangeEvent<HTMLInputElement>) => {
      onToggleHide(item.id, event.target.checked);
    },
    [item.id, onToggleHide]
  );

  const stopPropagation = useCallback(
    (event: React.SyntheticEvent<HTMLElement>) => {
      event.stopPropagation();
    },
    []
  );

  return (
    <div ref={ref} className={styles.rowContainer}>
      <div
        className={classNames(
          styles.row,
          isDragging && styles.isDragging,
          isHidden && styles.isHidden
        )}
      >
        <span className={styles.rankBadge}>#{index + 1}</span>
        <div className={styles.info}>
          <span className={styles.label}>{item.label}</span>
          <span className={styles.description}>{item.description}</span>
        </div>
        <label
          className={styles.hideToggle}
          title="Hide this region from platform pages and prevent monitoring or importing"
          onPointerDown={stopPropagation}
          onMouseDown={stopPropagation}
          onClick={stopPropagation}
        >
          <input
            type="checkbox"
            className={styles.hideCheckbox}
            checked={isHidden}
            aria-label={`Hide ${item.label}`}
            onChange={handleCheckboxChange}
          />
          <span className={styles.hideLabel}>Hide</span>
        </label>
        <div
          ref={handleRef}
          className={styles.dragHandle}
          title="Drag to reorder"
        >
          <Icon name={icons.GRIP} size={16} />
        </div>
      </div>
    </div>
  );
}

interface RegionOrderingSectionProps {
  hiddenRegions?: number[];
  onHiddenRegionsChange?: (hiddenRegions: number[]) => void;
  onOrderChange?: () => void;
}

function RegionOrderingSection({
  hiddenRegions = [],
  onHiddenRegionsChange,
  onOrderChange,
}: RegionOrderingSectionProps) {
  const storedOrder = useAddPlatformOption('regionOrder');
  const normalizedOrder = useMemo(
    () => normalizeRegionOrder(storedOrder),
    [storedOrder]
  );
  const hiddenSet = useMemo(() => new Set(hiddenRegions), [hiddenRegions]);

  const handleToggleHide = useCallback(
    (regionId: number, hidden: boolean) => {
      if (!onHiddenRegionsChange) {
        return;
      }

      const next = new Set(hiddenRegions);

      if (hidden) {
        next.add(regionId);
      } else {
        next.delete(regionId);
      }

      onHiddenRegionsChange(Array.from(next).sort((a, b) => a - b));
    },
    [hiddenRegions, onHiddenRegionsChange]
  );

  const [localIds, setLocalIds] = useState<string[] | null>(null);

  const itemsById = useMemo(
    () => new Map(PLATFORM_REGION_ITEMS.map((item) => [String(item.id), item])),
    []
  );

  const displayedItems = useMemo(() => {
    const activeIds = localIds ?? normalizedOrder.map((id) => String(id));
    return activeIds
      .map((id) => itemsById.get(id))
      .filter((item): item is PlatformRegionItem => Boolean(item));
  }, [localIds, normalizedOrder, itemsById]);

  const handleDragStart = useCallback(() => {
    setLocalIds(normalizedOrder.map((id) => String(id)));
  }, [normalizedOrder]);

  const handleDragOver = useCallback((event: DragOverEvent) => {
    setLocalIds((current) => (current ? move(current, event) : current));
  }, []);

  const handleDragEnd = useCallback(
    (event: DragEndEvent) => {
      setLocalIds((current) => {
        if (current && !event.canceled) {
          const nextIds = move(current, event);
          setAddPlatformOption(
            'regionOrder',
            nextIds.map((id) => Number(id))
          );
          onOrderChange?.();
        }

        return null;
      });
    },
    [onOrderChange]
  );

  const handleResetDefault = useCallback(() => {
    setLocalIds(null);
    setAddPlatformOption('regionOrder', [...DEFAULT_REGION_ORDER]);
    onOrderChange?.();
  }, [onOrderChange]);

  return (
    <FieldSet
      legend="Platform Region & Section Ordering (Drag & Drop)"
      caption="Drag and drop the sections below to customize the display order on every Platform page and set your global 1G1R regional priority. Check Hide on any region to hide it from platform pages and prevent anything in that region from being monitored or imported."
    >
      <div className={styles.container}>
        <div className={styles.headerRow}>
          <p className={styles.helpText}>
            Grab any row handle on the right to reorder platform sections and
            regions:
          </p>
          <button
            type="button"
            className={styles.resetButton}
            onClick={handleResetDefault}
          >
            Reset to Default Order
          </button>
        </div>

        <DragDropProvider
          onDragStart={handleDragStart}
          onDragOver={handleDragOver}
          onDragEnd={handleDragEnd}
        >
          <div className={styles.list}>
            {displayedItems.map((item, index) => (
              <SortableRegionRow
                key={item.id}
                item={item}
                index={index}
                isHidden={hiddenSet.has(item.id)}
                onToggleHide={handleToggleHide}
              />
            ))}
          </div>
        </DragDropProvider>
      </div>
    </FieldSet>
  );
}

export default RegionOrderingSection;
