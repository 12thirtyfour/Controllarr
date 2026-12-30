import React, { useEffect, useState } from 'react';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import { SortDirection } from 'Helpers/Props/sortDirections';
import { TableOptionsChangePayload } from 'typings/Table';
import GameRow from './GameRow';
import { RegionDisplayRow } from './platformRegionDisplayRows';

interface PlatformDetailsRegionTableProps {
  containerRef: React.RefObject<HTMLDivElement | null>;
  isExpanded: boolean;
  displayRows: RegionDisplayRow[];
  columns: Column[];
  sortKey: string;
  sortDirection: SortDirection;
  isToggling: boolean;
  togglingGameIds: number[];
  onSortPress: (sortKey: string, sortDirection?: SortDirection) => void;
  onTableOptionChange: (payload: TableOptionsChangePayload) => void;
  onToggleGroupExpand: (groupKey: string) => void;
  onMonitorGamePress: (
    gameId: number,
    value: boolean,
    options: { shiftKey: boolean }
  ) => void;
}

function PlatformDetailsRegionTable({
  containerRef,
  isExpanded,
  displayRows,
  columns,
  sortKey,
  sortDirection,
  isToggling,
  togglingGameIds,
  onSortPress,
  onTableOptionChange,
  onToggleGroupExpand,
  onMonitorGamePress,
}: PlatformDetailsRegionTableProps) {
  const [windowRange, setWindowRange] = useState({ start: 0, end: 60 });

  useEffect(() => {
    if (!isExpanded || displayRows.length <= 50) {
      return;
    }

    const container = containerRef.current;

    if (!container) {
      return;
    }

    const getScrollParent = (
      node: HTMLElement | null
    ): HTMLElement | Window => {
      let current = node?.parentElement;

      while (current) {
        const { overflowY } = window.getComputedStyle(current);

        if (overflowY === 'auto' || overflowY === 'scroll') {
          return current;
        }

        current = current.parentElement;
      }

      return window;
    };

    const scrollParent = getScrollParent(container);

    const updateWindow = () => {
      if (!containerRef.current) {
        return;
      }

      const containerRect = containerRef.current.getBoundingClientRect();
      const parentRect =
        scrollParent instanceof HTMLElement
          ? scrollParent.getBoundingClientRect()
          : { top: 0, height: window.innerHeight };

      const offsetTop = parentRect.top - containerRect.top;
      const vHeight = parentRect.height;
      const ROW_HEIGHT = 42;
      const OVERSCAN = 25;

      const start = Math.max(0, Math.floor(offsetTop / ROW_HEIGHT) - OVERSCAN);
      const visibleCount = Math.ceil(vHeight / ROW_HEIGHT);
      const end = Math.min(
        displayRows.length,
        start + visibleCount + 2 * OVERSCAN
      );

      setWindowRange((prev) => {
        if (
          Math.abs(prev.start - start) < 6 &&
          Math.abs(prev.end - end) < 6 &&
          end <= displayRows.length
        ) {
          return prev;
        }

        return { start, end };
      });
    };

    updateWindow();

    let ticking = false;

    const handleScroll = () => {
      if (!ticking) {
        window.requestAnimationFrame(() => {
          updateWindow();
          ticking = false;
        });
        ticking = true;
      }
    };

    scrollParent.addEventListener('scroll', handleScroll, { passive: true });
    window.addEventListener('resize', handleScroll, { passive: true });

    return () => {
      scrollParent.removeEventListener('scroll', handleScroll);
      window.removeEventListener('resize', handleScroll);
    };
  }, [containerRef, isExpanded, displayRows.length]);

  const isVirtual = isExpanded && displayRows.length > 50;
  const startIndex = isVirtual
    ? Math.min(windowRange.start, displayRows.length)
    : 0;
  const endIndex = isVirtual
    ? Math.min(Math.max(windowRange.end, startIndex + 1), displayRows.length)
    : displayRows.length;
  const visibleRows = isVirtual
    ? displayRows.slice(startIndex, endIndex)
    : displayRows;
  const topSpacerHeight = isVirtual ? startIndex * 42 : 0;
  const bottomSpacerHeight = isVirtual
    ? (displayRows.length - endIndex) * 42
    : 0;
  const visibleColumnCount = columns.filter(
    (col) => col.isVisible !== false
  ).length;

  return (
    <Table
      columns={columns}
      sortKey={sortKey}
      sortDirection={sortDirection}
      onSortPress={onSortPress}
      onTableOptionChange={onTableOptionChange}
    >
      <TableBody>
        {topSpacerHeight > 0 ? (
          <tr style={{ height: `${topSpacerHeight}px` }}>
            <td
              colSpan={visibleColumnCount}
              style={{
                padding: 0,
                border: 'none',
                height: `${topSpacerHeight}px`,
              }}
            />
          </tr>
        ) : null}

        {visibleRows.map((row) => {
          const {
            game,
            versionLabel,
            isAlternateGroup,
            alternateVersionCount,
            alternateType,
            isGroupExpanded,
            groupKey,
          } = row;

          return (
            <GameRow
              key={game.id}
              columns={columns}
              {...game}
              romVersionLabel={versionLabel}
              isAlternateGroup={isAlternateGroup}
              alternateVersionCount={alternateVersionCount}
              alternateType={alternateType}
              isGroupExpanded={isGroupExpanded}
              groupKey={groupKey}
              isSaving={isToggling && togglingGameIds.includes(game.id)}
              onToggleGroupExpand={onToggleGroupExpand}
              onMonitorGamePress={onMonitorGamePress}
            />
          );
        })}

        {bottomSpacerHeight > 0 ? (
          <tr style={{ height: `${bottomSpacerHeight}px` }}>
            <td
              colSpan={visibleColumnCount}
              style={{
                padding: 0,
                border: 'none',
                height: `${bottomSpacerHeight}px`,
              }}
            />
          </tr>
        ) : null}
      </TableBody>
    </Table>
  );
}

export default PlatformDetailsRegionTable;
