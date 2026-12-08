import formatUnit from 'Utilities/Number/formatUnit';
import { DurationInput, parseDurationMs } from './dateUtils';

function formatShortTimeSpan(timeSpan: DurationInput) {
  if (!timeSpan && timeSpan !== 0) {
    return '';
  }

  const totalMs = Math.max(0, parseDurationMs(timeSpan));
  const seconds = Math.floor(totalMs / 1000);
  const minutes = Math.floor(seconds / 60);
  const hours = Math.floor(minutes / 60);

  if (hours > 0) {
    return formatUnit(hours, 'hour');
  }

  if (minutes > 0) {
    return formatUnit(minutes, 'minute');
  }

  return formatUnit(seconds, 'second');
}

export default formatShortTimeSpan;
