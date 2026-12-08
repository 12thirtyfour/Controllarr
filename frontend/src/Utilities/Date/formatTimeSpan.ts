import formatUnit from 'Utilities/Number/formatUnit';
import padNumber from 'Utilities/Number/padNumber';
import { DurationInput, parseDurationMs } from './dateUtils';

function formatTimeSpan(timeSpan: DurationInput) {
  if (!timeSpan && timeSpan !== 0) {
    return '';
  }

  const totalMs = Math.max(0, parseDurationMs(timeSpan));
  const totalSeconds = Math.floor(totalMs / 1000);
  const days = Math.floor(totalSeconds / 86400);
  const hours = padNumber(Math.floor((totalSeconds % 86400) / 3600), 2);
  const minutes = padNumber(Math.floor((totalSeconds % 3600) / 60), 2);
  const seconds = padNumber(totalSeconds % 60, 2);

  const time = `${hours}:${minutes}:${seconds}`;

  if (days > 0) {
    return `${formatUnit(days, 'day', { unitDisplay: 'narrow' })} ${time}`;
  }

  return time;
}

export default formatTimeSpan;
