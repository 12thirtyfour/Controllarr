import { describe, expect, it, vi } from 'vitest';
import dateFilterPredicate from './dateFilterPredicate';

vi.mock('Utilities/String/translate', () => ({
  default: (key: string, tokens?: Record<string, string>) =>
    tokens?.formattedDate
      ? `${tokens.formattedDate} ${tokens.formattedTime}`
      : key,
}));
import formatDate from './formatDate';
import formatDateTime from './formatDateTime';
import formatShortTimeSpan from './formatShortTimeSpan';
import formatTime from './formatTime';
import formatTimeSpan from './formatTimeSpan';
import getRelativeDate from './getRelativeDate';
import isAfter from './isAfter';
import isBefore from './isBefore';
import isInNextWeek from './isInNextWeek';
import isToday from './isToday';
import isTomorrow from './isTomorrow';
import isYesterday from './isYesterday';

describe('Date utilities (native Intl/Date)', () => {
  it('formats date-only strings without UTC day shift', () => {
    expect(formatDate('2014-03-25', 'YYYY-MM-DD')).toBe('2014-03-25');
    expect(formatDate('2014-03-25', 'MMM D YYYY')).toBe('Mar 25 2014');
    expect(formatDate('2014-03', 'MMMM YYYY')).toBe('March 2014');
    expect(formatDate('', 'YYYY-MM-DD')).toBe('');
  });

  it('formats times with optional minute/second rules', () => {
    const d = new Date(2026, 5, 10, 14, 0, 5);
    expect(formatTime(d, 'h(:mm)a')).toBe('2pm');
    expect(formatTime(d, 'h(:mm)a', { includeMinuteZero: true })).toBe(
      '2:00pm'
    );
    expect(formatTime(d, 'HH:mm', { includeSeconds: true })).toBe('14:00:05');
  });

  it('formats date+time and rejects pre-1970 dates', () => {
    const d = new Date(2026, 4, 10, 9, 30, 0);
    expect(formatDateTime(d, 'YYYY-MM-DD', 'HH:mm')).toContain('2026-05-10');
    expect(formatDateTime('1960-01-01', 'YYYY-MM-DD', 'HH:mm')).toBe('');
  });

  it('parses and formats C# TimeSpan and millisecond durations', () => {
    expect(formatTimeSpan('1.02:03:04')).toBe('1d 02:03:04');
    expect(formatTimeSpan('00:05:09')).toBe('00:05:09');
    expect(formatTimeSpan(90_000)).toBe('00:01:30');
    expect(formatShortTimeSpan(120_000)).toBe('2 minutes');
  });

  it('evaluates relative day predicates and dateFilterPredicate', () => {
    const now = new Date();
    const yesterday = new Date(now.getTime() - 86_400_000);
    const tomorrow = new Date(now.getTime() + 86_400_000);
    const inThreeDays = new Date(now.getTime() + 3 * 86_400_000);

    expect(isToday(now)).toBe(true);
    expect(isYesterday(yesterday)).toBe(true);
    expect(isTomorrow(tomorrow)).toBe(true);
    expect(isInNextWeek(inThreeDays)).toBe(true);
    expect(isAfter(tomorrow)).toBe(true);
    expect(isBefore(yesterday)).toBe(true);

    expect(
      dateFilterPredicate(yesterday, { time: 'days', value: 2 }, 'inLast')
    ).toBe(true);
    expect(
      getRelativeDate({
        date: now.toISOString(),
        shortDateFormat: 'YYYY-MM-DD',
        showRelativeDates: true,
      })
    ).toBe('Today');
  });
});
