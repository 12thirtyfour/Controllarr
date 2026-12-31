import { FilterDateType } from 'Helpers/Props/filterTypes';
import { addOffset, DateInput, parseDate } from './dateUtils';

function isBefore(
  date: DateInput,
  offsets: Partial<Record<FilterDateType, number>> = {}
) {
  const parsed = parseDate(date);

  if (!parsed) {
    return false;
  }

  const offsetTime = addOffset(new Date(), offsets);
  return parsed.getTime() < offsetTime.getTime();
}

export default isBefore;
