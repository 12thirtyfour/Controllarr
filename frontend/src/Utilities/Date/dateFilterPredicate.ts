import { FilterType } from 'Helpers/Props/filterTypes';
import isAfter from 'Utilities/Date/isAfter';
import isBefore from 'Utilities/Date/isBefore';
import { DateInput, parseDate } from './dateUtils';

export default function (
  itemValue: DateInput,
  filterValue: string | { time: string; value: number },
  type: FilterType
) {
  const parsedItem = parseDate(itemValue);

  if (!parsedItem) {
    return false;
  }

  if (typeof filterValue === 'string') {
    const parsedFilter = parseDate(filterValue);

    if (!parsedFilter) {
      return false;
    }

    if (type === 'lessThan') {
      return parsedItem.getTime() === parsedFilter.getTime();
    }

    if (type === 'greaterThan') {
      return parsedItem.getTime() > parsedFilter.getTime();
    }

    return false;
  }

  if (type === 'inLast') {
    return (
      isAfter(parsedItem, { [filterValue.time]: filterValue.value * -1 }) &&
      isBefore(parsedItem)
    );
  }

  if (type === 'notInLast') {
    return isBefore(parsedItem, {
      [filterValue.time]: filterValue.value * -1,
    });
  }

  if (type === 'inNext') {
    return (
      isAfter(parsedItem) &&
      isBefore(parsedItem, { [filterValue.time]: filterValue.value })
    );
  }

  if (type === 'notInNext') {
    return isAfter(parsedItem, { [filterValue.time]: filterValue.value });
  }

  return false;
}
