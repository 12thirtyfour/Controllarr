import formatDateTime from 'Utilities/Date/formatDateTime';
import formatTime from 'Utilities/Date/formatTime';
import isInNextWeek from 'Utilities/Date/isInNextWeek';
import isToday from 'Utilities/Date/isToday';
import isTomorrow from 'Utilities/Date/isTomorrow';
import isYesterday from 'Utilities/Date/isYesterday';
import translate from 'Utilities/String/translate';
import { formatWithPattern, parseDate } from './dateUtils';

interface GetRelativeDateOptions {
  date?: string;
  shortDateFormat: string;
  showRelativeDates: boolean;
  timeFormat?: string;
  includeSeconds?: boolean;
  timeForToday?: boolean;
  includeTime?: boolean;
}

function getRelativeDate({
  date,
  shortDateFormat,
  showRelativeDates,
  timeFormat,
  includeSeconds = false,
  timeForToday = false,
  includeTime = false,
}: GetRelativeDateOptions) {
  const parsed = parseDate(date);

  if (!parsed || parsed.getFullYear() < 1970) {
    return '';
  }

  if ((includeTime || timeForToday) && !timeFormat) {
    throw new Error(
      "getRelativeDate: 'timeFormat' is required when 'includeTime' or 'timeForToday' is true"
    );
  }

  const isTodayDate = isToday(parsed);
  const time = timeFormat
    ? formatTime(parsed, timeFormat, {
        includeMinuteZero: true,
        includeSeconds,
      })
    : '';

  if (isTodayDate && timeForToday) {
    return time;
  }

  if (!showRelativeDates) {
    return formatWithPattern(parsed, shortDateFormat);
  }

  if (isYesterday(parsed)) {
    return includeTime
      ? translate('YesterdayAt', { time })
      : translate('Yesterday');
  }

  if (isTodayDate) {
    return includeTime ? translate('TodayAt', { time }) : translate('Today');
  }

  if (isTomorrow(parsed)) {
    return includeTime
      ? translate('TomorrowAt', { time })
      : translate('Tomorrow');
  }

  if (isInNextWeek(parsed)) {
    const day = getDayOfWeek(parsed.getDay());

    return includeTime ? translate('DayOfWeekAt', { day, time }) : day;
  }

  return includeTime && timeFormat
    ? formatDateTime(parsed, shortDateFormat, timeFormat, {
        includeSeconds,
      })
    : formatWithPattern(parsed, shortDateFormat);
}

export default getRelativeDate;

function getDayOfWeek(dayNumber: number) {
  switch (dayNumber) {
    case 0:
      return translate('Sunday');
    case 1:
      return translate('Monday');
    case 2:
      return translate('Tuesday');
    case 3:
      return translate('Wednesday');
    case 4:
      return translate('Thursday');
    case 5:
      return translate('Friday');
    case 6:
      return translate('Saturday');
    default:
      return '';
  }
}
