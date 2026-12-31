import React, { useCallback, useEffect, useState } from 'react';
import GameGridCard from './GameGridCard';
import { RegionDisplayRow } from './platformRegionDisplayRows';
import styles from './PlatformDetailsRegion.module.css';

interface PlatformDetailsRegionGridProps {
  platformId: number;
  regionNumber: number;
  displayRows: RegionDisplayRow[];
  resetKey: string;
}

function PlatformDetailsRegionGrid({
  platformId,
  regionNumber,
  displayRows,
  resetKey,
}: PlatformDetailsRegionGridProps) {
  const [gridVisibleCount, setGridVisibleCount] = useState(120);

  useEffect(() => {
    setGridVisibleCount(120);
  }, [resetKey, platformId, regionNumber]);

  const handleShowMoreGrid = useCallback(() => {
    setGridVisibleCount((count) => count + 120);
  }, []);

  return (
    <>
      <div className={styles.gameGrid}>
        {displayRows.slice(0, gridVisibleCount).map((row) => (
          <GameGridCard
            key={row.game.id}
            game={row.game}
            platformId={platformId}
            versionLabel={row.versionLabel}
          />
        ))}
      </div>

      {displayRows.length > gridVisibleCount ? (
        <div className={styles.gridShowMoreContainer}>
          <button
            type="button"
            className={styles.gridShowMoreButton}
            onClick={handleShowMoreGrid}
          >
            Show more ({displayRows.length - gridVisibleCount} remaining)
          </button>
        </div>
      ) : null}
    </>
  );
}

export default PlatformDetailsRegionGrid;
