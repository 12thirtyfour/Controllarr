import { DateInput, parseDate } from './dateUtils';

function isInNextWeek(date: DateInput) {
  const parsed = parseDate(date);

  if (!parsed) {
    return false;
  }

  const now = new Date();
  const end = new Date(now.getTime());
  end.setDate(end.getDate() + 6);
  end.setHours(23, 59, 59, 999);

  const t = parsed.getTime();
  return t > now.getTime() && t < end.getTime();
}

export default isInNextWeek;
