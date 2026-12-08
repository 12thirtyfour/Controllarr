import { DateInput, isSameDay } from './dateUtils';

function isToday(date: DateInput) {
  return isSameDay(date, new Date());
}

export default isToday;
