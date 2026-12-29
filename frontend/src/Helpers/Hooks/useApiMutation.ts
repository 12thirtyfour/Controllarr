import { useMutation, UseMutationOptions } from '@tanstack/react-query';
import { useMemo, useRef } from 'react';
import ModelBase from 'App/ModelBase';
import {
  ValidationError,
  ValidationFailure,
  ValidationWarning,
} from 'typings/pending';
import fetchJson, {
  ApiError,
  FetchJsonOptions,
} from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import getQueryString, { QueryParams } from 'Utilities/Fetch/getQueryString';
import { ValidationFailures } from 'Utilities/selectSettings';
import { useStableValue } from './useApiQuery';

interface MutationOptions<T, TData>
  extends Omit<FetchJsonOptions<TData>, 'method'> {
  method: 'POST' | 'PUT' | 'DELETE';
  mutationOptions?: Omit<UseMutationOptions<T, ApiError, TData>, 'mutationFn'>;
  queryParams?: QueryParams;
}

function useApiMutation<T, TData>(options: MutationOptions<T, TData>) {
  const {
    path,
    method,
    timeout,
    signal: optionSignal,
    queryParams,
    headers,
    body,
    mutationOptions,
    ...otherOptions
  } = options;

  const stableQueryParams = useStableValue(queryParams);
  const stableHeaders = useStableValue(headers);
  const stableBody = useStableValue(body);
  const stableOtherOptions = useStableValue(otherOptions);

  const requestOptions = useMemo(() => {
    return {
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

  const requestOptionsRef = useRef(requestOptions);
  requestOptionsRef.current = requestOptions;

  return useMutation<T, ApiError, TData>({
    ...mutationOptions,
    mutationFn: async (data?: TData) => {
      const { path: requestPath, ...otherRequestOptions } =
        requestOptionsRef.current;

      return fetchJson<T, TData>({
        path: requestPath,
        ...otherRequestOptions,
        body: data,
      });
    },
  });
}

export default useApiMutation;

export function getValidationFailures(
  error?: ApiError | null
): ValidationFailures {
  if (!error || error.statusCode !== 400 || !Array.isArray(error.statusBody)) {
    return {
      errors: [],
      warnings: [],
    };
  }

  return (error.statusBody as ValidationFailure[]).reduce(
    (acc: ValidationFailures, failure: ValidationFailure) => {
      if (failure.isWarning) {
        acc.warnings.push(failure as ValidationWarning);
      } else {
        acc.errors.push(failure as ValidationError);
      }

      return acc;
    },
    {
      errors: [],
      warnings: [],
    }
  );
}

export function addOrUpdateQueryClientItem<
  T extends ModelBase,
  K extends keyof T
>(oldData: T[] = [], newItem: T, key: K) {
  const existingIndex = oldData.findIndex((item) => item[key] === newItem[key]);

  if (existingIndex === -1) {
    return [...oldData, newItem];
  }

  return oldData.map((item) => (item[key] === newItem[key] ? newItem : item));
}
