import React from 'react';
import { useQueueDetailsForSeries } from 'Activity/Queue/Details/QueueDetailsProvider';
import Label from 'Components/Label';
import { kinds, sizes } from 'Helpers/Props';

function getGameCountKind(
  monitored: boolean,
  romFileCount: number,
  gameCount: number,
  isDownloading: boolean
) {
  if (isDownloading) {
    return kinds.PURPLE;
  }

  if (romFileCount === gameCount && gameCount > 0) {
    return kinds.SUCCESS;
  }

  if (!monitored) {
    return kinds.WARNING;
  }

  return kinds.DANGER;
}

interface RegionProgressLabelProps {
  className: string;
  platformId: number;
  regionNumber: number;
  monitored: boolean;
  gameCount: number;
  romFileCount: number;
  totalGameCount: number;
}

function RegionProgressLabel({
  className,
  platformId,
  regionNumber,
  monitored,
  gameCount,
  romFileCount,
  totalGameCount,
}: RegionProgressLabelProps) {
  const queueDetails = useQueueDetailsForSeries(platformId, regionNumber);

  const newDownloads = queueDetails.count - queueDetails.gamesWithFiles;
  const text = newDownloads
    ? `${romFileCount} + ${newDownloads} / ${gameCount} / ${totalGameCount}`
    : `${romFileCount} / ${gameCount} / ${totalGameCount}`;

  return (
    <Label
      className={className}
      kind={getGameCountKind(
        monitored,
        romFileCount,
        gameCount,
        queueDetails.count > 0
      )}
      size={sizes.LARGE}
    >
      <span>{text}</span>
    </Label>
  );
}

export default RegionProgressLabel;
