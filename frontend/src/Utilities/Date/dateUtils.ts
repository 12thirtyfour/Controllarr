import { FilterDateType } from 'Helpers/Props/filterTypes';
import padNumber from 'Utilities/Number/padNumber';

export type DateInput = Date | string | number | null | undefined;
export type DurationInput = string | number | null | undefined;

let currentLocale = 'en';
let defaultTimeZone: string | undefined = undefined;

export function setDateLocale(locale?: string) {
  currentLocale = locale && locale.trim() ? locale.trim() : 'en';
}

export function getDateLocale(): string {
  return currentLocale;
}

export function setDefaultTimeZone(timeZone?: string) {
  if (!timeZone || !timeZone.trim()) {
    defaultTimeZone = undefined;
    return;
  }

  // Validate IANA timezone via Intl.DateTimeFormat; throws RangeError if invalid
  new Intl.DateTimeFormat(currentLocale, { timeZone }).format(new Date());
  defaultTimeZone = timeZone;
}

export function parseDate(input: DateInput): Date | null {
  if (input === null || input === undefined || input === '') {
    return null;
  }

  if (input instanceof Date) {
    return isNaN(input.getTime()) ? null : input;
  }

  if (typeof input === 'number') {
    const d = new Date(input);
    return isNaN(d.getTime()) ? null : d;
  }

  const trimmed = input.trim();

  if (!trimmed) {
    return null;
  }

  // Date-only strings (YYYY-MM or YYYY-MM-DD) should be parsed in local time
  // rather than UTC midnight (which shifts backward in negative UTC offsets).
  const dateOnlyMatch = /^(\d{4})-(\d{2})(?:-(\d{2}))?$/.exec(trimmed);

  if (dateOnlyMatch) {
    const year = Number(dateOnlyMatch[1]);
    const month = Number(dateOnlyMatch[2]);
    const day = dateOnlyMatch[3] ? Number(dateOnlyMatch[3]) : 1;
    const d = new Date(year, month - 1, day, 0, 0, 0, 0);
    return isNaN(d.getTime()) ? null : d;
  }

  const d = new Date(trimmed);
  return isNaN(d.getTime()) ? null : d;
}

function getZonedParts(date: Date) {
  const options: Intl.DateTimeFormatOptions = {
    year: 'numeric',
    month: 'numeric',
    day: 'numeric',
    hour: 'numeric',
    minute: 'numeric',
    second: 'numeric',
    hour12: false,
  };

  if (defaultTimeZone) {
    options.timeZone = defaultTimeZone;
  }

  const parts = new Intl.DateTimeFormat('en-US', options).formatToParts(date);
  const map: Record<string, number> = {};

  for (const part of parts) {
    if (part.type !== 'literal') {
      map[part.type] = Number(part.value);
    }
  }

  // Intl hour12:false can emit 24 for midnight in some environments
  const hour = map.hour === 24 ? 0 : map.hour ?? date.getHours();

  return {
    year: map.year ?? date.getFullYear(),
    month: map.month ?? date.getMonth() + 1,
    day: map.day ?? date.getDate(),
    hour,
    minute: map.minute ?? date.getMinutes(),
    second: map.second ?? date.getSeconds(),
  };
}

function getTimeZoneOffsetString(date: Date, withColon: boolean): string {
  const offsetMinutes = -date.getTimezoneOffset();
  const sign = offsetMinutes >= 0 ? '+' : '-';
  const abs = Math.abs(offsetMinutes);
  const hh = padNumber(Math.floor(abs / 60), 2);
  const mm = padNumber(abs % 60, 2);
  return withColon ? `${sign}${hh}:${mm}` : `${sign}${hh}${mm}`;
}

const TOKEN_REGEX =
  /\[([^\]]+)\]|YYYY|YY|MMMM|MMM|MM|M|dddd|ddd|DD|D|HH|H|hh|h|mm|m|ss|s|A|a|ZZ|Z/g;

export function formatWithPattern(input: DateInput, pattern: string): string {
  const date = parseDate(input);

  if (!date || !pattern) {
    return '';
  }

  const parts = getZonedParts(date);
  const tzOpt = defaultTimeZone ? { timeZone: defaultTimeZone } : {};

  return pattern.replace(TOKEN_REGEX, (match, escaped) => {
    if (escaped !== undefined) {
      return escaped;
    }

    switch (match) {
      case 'YYYY':
        return String(parts.year);
      case 'YY':
        return padNumber(parts.year % 100, 2);
      case 'MMMM':
        return new Intl.DateTimeFormat(currentLocale, {
          month: 'long',
          ...tzOpt,
        }).format(date);
      case 'MMM':
        return new Intl.DateTimeFormat(currentLocale, {
          month: 'short',
          ...tzOpt,
        }).format(date);
      case 'MM':
        return padNumber(parts.month, 2);
      case 'M':
        return String(parts.month);
      case 'dddd':
        return new Intl.DateTimeFormat(currentLocale, {
          weekday: 'long',
          ...tzOpt,
        }).format(date);
      case 'ddd':
        return new Intl.DateTimeFormat(currentLocale, {
          weekday: 'short',
          ...tzOpt,
        }).format(date);
      case 'DD':
        return padNumber(parts.day, 2);
      case 'D':
        return String(parts.day);
      case 'HH':
        return padNumber(parts.hour, 2);
      case 'H':
        return String(parts.hour);

      case 'hh': {
        const h12 = parts.hour % 12 || 12;
        return padNumber(h12, 2);
      }

      case 'h':
        return String(parts.hour % 12 || 12);
      case 'mm':
        return padNumber(parts.minute, 2);
      case 'm':
        return String(parts.minute);
      case 'ss':
        return padNumber(parts.second, 2);
      case 's':
        return String(parts.second);
      case 'A':
        return parts.hour >= 12 ? 'PM' : 'AM';
      case 'a':
        return parts.hour >= 12 ? 'pm' : 'am';
      case 'Z':
        return getTimeZoneOffsetString(date, true);
      case 'ZZ':
        return getTimeZoneOffsetString(date, false);
      default:
        return match;
    }
  });
}

export function addOffset(
  base: Date,
  offsets: Partial<Record<FilterDateType, number>> = {}
): Date {
  const result = new Date(base.getTime());

  Object.entries(offsets).forEach(([unit, amount]) => {
    if (!amount) {
      return;
    }

    switch (unit as FilterDateType) {
      case 'seconds':
        result.setSeconds(result.getSeconds() + amount);
        break;
      case 'minutes':
        result.setMinutes(result.getMinutes() + amount);
        break;
      case 'hours':
        result.setHours(result.getHours() + amount);
        break;
      case 'days':
        result.setDate(result.getDate() + amount);
        break;
      case 'weeks':
        result.setDate(result.getDate() + amount * 7);
        break;
      case 'months':
        result.setMonth(result.getMonth() + amount);
        break;
      default:
        break;
    }
  });

  return result;
}

export function isSameDay(a: DateInput, b: DateInput): boolean {
  const da = parseDate(a);
  const db = parseDate(b);

  if (!da || !db) {
    return false;
  }

  const pa = getZonedParts(da);
  const pb = getZonedParts(db);
  return pa.year === pb.year && pa.month === pb.month && pa.day === pb.day;
}

export function parseDurationMs(input: DurationInput): number {
  if (input === null || input === undefined || input === '') {
    return 0;
  }

  if (typeof input === 'number') {
    return isNaN(input) ? 0 : input;
  }

  const trimmed = input.trim();

  if (!trimmed) {
    return 0;
  }

  // Numeric string (milliseconds)
  if (/^-?\d+(?:\.\d+)?$/.test(trimmed)) {
    return Number(trimmed);
  }

  // .NET TimeSpan: [d.]hh:mm:ss[.fffffff]
  const tsMatch =
    /^(-)?(?:(\d+)\.)?(\d{1,2}):(\d{2}):(\d{2})(?:\.(\d+))?$/.exec(trimmed);

  if (tsMatch) {
    const sign = tsMatch[1] ? -1 : 1;
    const days = tsMatch[2] ? Number(tsMatch[2]) : 0;
    const hours = Number(tsMatch[3]);
    const minutes = Number(tsMatch[4]);
    const seconds = Number(tsMatch[5]);
    const fracMs = tsMatch[6]
      ? Math.round(Number(`0.${tsMatch[6]}`) * 1000)
      : 0;
    return (
      sign *
      ((((days * 24 + hours) * 60 + minutes) * 60 + seconds) * 1000 + fracMs)
    );
  }

  // ISO-8601 duration: PnDTnHnMnS
  const isoMatch =
    /^P(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+(?:\.\d+)?)S)?)?$/i.exec(
      trimmed
    );

  if (isoMatch) {
    const days = isoMatch[1] ? Number(isoMatch[1]) : 0;
    const hours = isoMatch[2] ? Number(isoMatch[2]) : 0;
    const minutes = isoMatch[3] ? Number(isoMatch[3]) : 0;
    const seconds = isoMatch[4] ? Number(isoMatch[4]) : 0;
    return (((days * 24 + hours) * 60 + minutes) * 60 + seconds) * 1000;
  }

  return 0;
}

export function formatRelativeFromNow(input: DateInput): string {
  const date = parseDate(input);

  if (!date) {
    return '';
  }

  const diffSeconds = Math.round((date.getTime() - Date.now()) / 1000);
  const absSeconds = Math.abs(diffSeconds);
  const rtf = new Intl.RelativeTimeFormat(currentLocale, { numeric: 'auto' });

  if (absSeconds < 45) {
    return rtf.format(diffSeconds, 'second');
  }

  const diffMinutes = Math.round(diffSeconds / 60);

  if (Math.abs(diffMinutes) < 45) {
    return rtf.format(diffMinutes, 'minute');
  }

  const diffHours = Math.round(diffMinutes / 60);

  if (Math.abs(diffHours) < 22) {
    return rtf.format(diffHours, 'hour');
  }

  const diffDays = Math.round(diffHours / 24);

  if (Math.abs(diffDays) < 26) {
    return rtf.format(diffDays, 'day');
  }

  const diffMonths = Math.round(diffDays / 30);

  if (Math.abs(diffMonths) < 11) {
    return rtf.format(diffMonths, 'month');
  }

  const diffYears = Math.round(diffDays / 365);
  return rtf.format(diffYears, 'year');
}
