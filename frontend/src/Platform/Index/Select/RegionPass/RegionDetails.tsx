import React, { useMemo } from 'react';
import { parseHiddenRegions } from 'AddPlatform/addPlatformOptionsStore';
import { Season } from 'Platform/Platform';
import { useMediaManagementSettingsValues } from 'Settings/MediaManagement/useMediaManagementSettings';
import translate from 'Utilities/String/translate';
import RegionPassSeason from './RegionPassRegion';
import styles from './RegionDetails.module.css';

interface RegionDetailsProps {
  seriesId: number;
  seasons: Season[];
}

function RegionDetails(props: RegionDetailsProps) {
  const { seriesId, seasons } = props;
  const mediaSettings = useMediaManagementSettingsValues();
  const hiddenRegionSet = useMemo(
    () => new Set(parseHiddenRegions(mediaSettings?.hiddenRegions)),
    [mediaSettings?.hiddenRegions]
  );

  const visibleSeasons = useMemo(() => {
    return seasons.filter(
      (s) =>
        !hiddenRegionSet.has(s.seasonNumber) &&
        !(s.seasonNumber === 99 && hiddenRegionSet.has(-1)) &&
        (!s.statistics || s.statistics.totalGameCount > 0)
    );
  }, [seasons, hiddenRegionSet]);

  const latestSeasons = useMemo(() => {
    return visibleSeasons.slice(Math.max(visibleSeasons.length - 25, 0));
  }, [visibleSeasons]);

  return (
    <div className={styles.seasons}>
      {latestSeasons.map((season) => {
        const { seasonNumber, monitored, statistics } = season;

        return (
          <RegionPassSeason
            key={seasonNumber}
            seriesId={seriesId}
            seasonNumber={seasonNumber}
            monitored={monitored}
            statistics={statistics}
          />
        );
      })}

      {latestSeasons.length < visibleSeasons.length ? (
        <div className={styles.truncated}>
          {translate('RegionPassTruncated')}
        </div>
      ) : null}
    </div>
  );
}

export default RegionDetails;
