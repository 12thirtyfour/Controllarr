import { DateInput, isSameDay } from './dateUtils';

function isYesterday(date: DateInput) {
  const yesterday = new Date();
  yesterday.setDate(yesterday.getDate() - 1);
  return isSameDay(date, yesterday);
}

export default isYesterday;
