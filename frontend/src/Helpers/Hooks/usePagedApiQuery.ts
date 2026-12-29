import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';
import { PropertyFilter } from 'Filters/Filter';
import { SortDirection } from 'Helpers/Props/sortDirections';
import fetchJson from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import getQueryString from 'Utilities/Fetch/getQueryString';
import { QueryOptions, useStableValue } from './useApiQuery';

interface PagedQueryOptions<T> extends QueryOptions<PagedQueryResponse<T>> {
  page: number;
  pageSize: number;
  sortKey?: string;
  sortDirection?: SortDirection;
  filters?: PropertyFilter[];
}

export interface PagedQueryResponse<T> {
  page: number;
  pageSize: number;
  sortKey: string;
  sortDirection: string;
  totalRecords: number;
  totalPages: number;
  records: T[];
}

const DEFAULT_RECORDS: never[] = [];

const usePagedApiQuery = <T>(options: PagedQueryOptions<T>) => {
  const {
    path,
    page,
    pageSize,
    sortKey,
    sortDirection,
    filters,
    queryParams,
    queryOptions,
    headers,
    body,
    method,
    timeout,
    signal: optionSignal,
    ...otherOptions
  } = options;

  const stableQueryParams = useStableValue(queryParams);
  const stableFilters = useStableValue(filters);
  const stableHeaders = useStableValue(headers);
  const stableBody = useStableValue(body);
  const stableOtherOptions = useStableValue(otherOptions);

  const { requestOptions, queryKey } = useMemo(() => {
    return {
      queryKey: [
        path,
        stableQueryParams,
        page,
        pageSize,
        sortKey,
        sortDirection,
        stableFilters,
      ],
      requestOptions: {
        ...stableOtherOptions,
        method,
        timeout,
        body: stableBody,
        signal: optionSignal,
        path:
          getQueryPath(path) +
          getQueryString({
            ...stableQueryParams,
            page,
            pageSize,
            sortKey,
            sortDirection,
            filters: stableFilters,
          }),
        headers: {
          ...stableHeaders,
          'X-Api-Key': window.Controllarr.apiKey,
          'X-Controllarr-Client': 'Controllarr',
        },
      },
    };
  }, [
    path,
    page,
    pageSize,
    sortKey,
    sortDirection,
    method,
    timeout,
    optionSignal,
    stableQueryParams,
    stableFilters,
    stableHeaders,
    stableBody,
    stableOtherOptions,
  ]);

  const { data, ...query } = useQuery({
    ...queryOptions,
    queryKey,
    queryFn: async ({ signal }) => {
      const response = await fetchJson<PagedQueryResponse<T>, unknown>({
        ...requestOptions,
        signal,
      });

      return {
        ...response,
        totalPages: Math.max(Math.ceil(response.totalRecords / pageSize), 1),
      };
    },
    placeholderData: keepPreviousData,
  });

  return {
    ...query,
    queryKey,
    records: data?.records ?? DEFAULT_RECORDS,
    totalRecords: data?.totalRecords ?? 0,
    totalPages: data?.totalPages ?? 0,
  };
};

export default usePagedApiQuery;
