import React, { useCallback } from 'react';
import Link from 'Components/Link/Link';
import formatSeason from 'Region/formatRegion';
import styles from './SelectRegionRow.module.css';

interface SelectRegionRowProps {
  regionNumber: number;
  onSeasonSelect(season: number): unknown;
}

function SelectRegionRow(props: SelectRegionRowProps) {
  const { regionNumber, onSeasonSelect } = props;

  const onSeasonSelectWrapper = useCallback(() => {
    onSeasonSelect(regionNumber);
  }, [regionNumber, onSeasonSelect]);

  return (
    <Link
      className={styles.season}
      component="div"
      onPress={onSeasonSelectWrapper}
    >
      {formatSeason(regionNumber)}
    </Link>
  );
}

export default SelectRegionRow;
