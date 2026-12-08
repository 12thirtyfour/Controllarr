import { DateInput, isSameDay } from './dateUtils';

function isTomorrow(date: DateInput) {
  const tomorrow = new Date();
  tomorrow.setDate(tomorrow.getDate() + 1);
  return isSameDay(date, tomorrow);
}

export default isTomorrow;
