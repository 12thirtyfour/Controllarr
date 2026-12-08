import { DateInput, formatWithPattern } from './dateUtils';

function formatDate(date: DateInput, dateFormat: string) {
  if (!date) {
    return '';
  }

  return formatWithPattern(date, dateFormat);
}

export default formatDate;
