import React from 'react';
import Label from 'Components/Label';
import { kinds } from 'Helpers/Props';
import { QualityModel } from 'Quality/Quality';
import formatBytes from 'Utilities/Number/formatBytes';

function getTooltip(
  title: string,
  size: number | undefined
) {
  if (!title) {
    return;
  }

  if (size) {
    title += ` - ${formatBytes(size)}`;
  }

  return title;
}

interface GameQualityProps {
  className?: string;
  title?: string;
  quality: QualityModel;
  size?: number;
  isCutoffNotMet?: boolean;
}

function GameQuality(props: GameQualityProps) {
  const {
    className,
    title = '',
    quality,
    size,
    isCutoffNotMet,
  } = props;

  if (!quality) {
    return null;
  }

  return (
    <span>
      <Label
        className={className}
        kind={isCutoffNotMet ? kinds.INVERSE : kinds.DEFAULT}
        title={getTooltip(title, size)}
      >
        {quality.quality.name}
      </Label>
    </span>
  );
}

export default GameQuality;
