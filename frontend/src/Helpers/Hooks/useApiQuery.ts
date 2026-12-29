import { UndefinedInitialDataOptions, useQuery } from '@tanstack/react-query';
import { useMemo, useRef } from 'react';
import fetchJson, {
  ApiError,
  FetchJsonOptions,
} from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import getQueryString, { QueryParams } from 'Utilities/Fetch/getQueryString';

function serializeValue(value: unknown): unknown {
  if (value === undefined || value === null || typeof value !== 'object') {
    return value;
  }

  if (value instanceof Headers) {
    return JSON.stringify(Array.from(value.entries()));
  }

  try {
    return JSON.stringify(value);
  } catch {
    return value;
  }
}

export function useStableValue<T>(value: T): T {
  const key = serializeValue(value);
  const ref = useRef<{ key: unknown; value: T }>({ key, value });

  if (!Object.is(ref.current.key, key)) {
    ref.current = { key, value };
  }

  return ref.current.value;
}

export interface QueryOptions<T> extends FetchJsonOptions<unknown> {
  queryParams?: QueryParams;
  queryOptions?:
    | Omit<
        UndefinedInitialDataOptions<Readonly<T>, ApiError>,
        'queryKey' | 'queryFn'
      >
    | undefined;
}

const useApiQuery = <T>(options: QueryOptions<T>) => {
  const {
    path,
    queryOptions,
    queryParams,
    headers,
    body,
    method,
    timeout,
    signal: optionSignal,
    ...otherOptions
  } = options;

  const stableQueryParams = useStableValue(queryParams);
  const stableHeaders = useStableValue(headers);
  const stableBody = useStableValue(body);
  const stableOtherOptions = useStableValue(otherOptions);

  const { queryKey, requestOptions } = useMemo(() => {
    return {
      queryKey: stableQueryParams ? [path, stableQueryParams] : [path],
      requestOptions: {
        ...stableOtherOptions,
        method,
        timeout,
        body: stableBody,
        signal: optionSignal,
        path: getQueryPath(path) + getQueryString(stableQueryParams),
        headers: {
          ...stableHeaders,
          'X-Api-Key': window.Controllarr.apiKey,
          'X-Controllarr-Client': 'Controllarr',
        },
      },
    };
  }, [
    path,
    method,
    timeout,
    optionSignal,
    stableQueryParams,
    stableHeaders,
    stableBody,
    stableOtherOptions,
  ]);

  return {
    queryKey,
    ...useQuery({
      ...queryOptions,
      queryKey,
      queryFn: async ({ signal }) =>
        fetchJson<Readonly<T>, unknown>({ ...requestOptions, signal }),
    }),
  };
};

export default useApiQuery;
