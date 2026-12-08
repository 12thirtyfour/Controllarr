import translate from 'Utilities/String/translate';
import { DateInput, formatWithPattern, parseDate } from './dateUtils';
import formatTime from './formatTime';
import isToday from './isToday';
import isTomorrow from './isTomorrow';
import isYesterday from './isYesterday';

function getRelativeDay(date: DateInput, includeRelativeDate: boolean) {
  if (!includeRelativeDate) {
    return '';
  }

  if (isYesterday(date)) {
    return translate('Yesterday');
  }

  if (isToday(date)) {
    return translate('Today');
  }

  if (isTomorrow(date)) {
    return translate('Tomorrow');
  }

  return '';
}

function formatDateTime(
  date: DateInput,
  dateFormat: string,
  timeFormat: string,
  { includeSeconds = false, includeRelativeDay = false } = {}
) {
  const dateTime = parseDate(date);

  if (!dateTime || dateTime.getFullYear() < 1970) {
    return '';
  }

  const relativeDay = getRelativeDay(dateTime, includeRelativeDay);
  const formattedDate = formatWithPattern(dateTime, dateFormat);
  const formattedTime = formatTime(dateTime, timeFormat, {
    includeMinuteZero: true,
    includeSeconds,
  });

  if (relativeDay) {
    return translate('FormatDateTimeRelative', {
      relativeDay,
      formattedDate,
      formattedTime,
    });
  }

  return translate('FormatDateTime', { formattedDate, formattedTime });
}

export default formatDateTime;
