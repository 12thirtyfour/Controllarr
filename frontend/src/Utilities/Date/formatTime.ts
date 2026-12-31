import { DateInput, formatWithPattern, parseDate } from './dateUtils';

function formatTime(
  date: DateInput,
  timeFormat: string,
  { includeMinuteZero = false, includeSeconds = false } = {}
) {
  if (!date) {
    return '';
  }

  const time = parseDate(date);

  if (!time) {
    return '';
  }

  if (includeSeconds) {
    timeFormat = timeFormat.replace(/\(?:mm\)?/, ':mm:ss');
  } else if (includeMinuteZero || time.getMinutes() !== 0) {
    timeFormat = timeFormat.replace('(:mm)', ':mm');
  } else {
    timeFormat = timeFormat.replace('(:mm)', '');
  }

  return formatWithPattern(time, timeFormat);
}

export default formatTime;
