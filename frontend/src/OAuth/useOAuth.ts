import {
  MutableRefObject,
  useCallback,
  useEffect,
  useRef,
  useState,
} from 'react';
import { type Error } from 'App/State/AppSectionState';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import requestAction from 'Utilities/requestAction';

const callbackUrl = `${window.location.origin}${window.Controllarr.urlBase}/oauth.html`;

interface OAuthResult {
  [key: string]: string | number | boolean;
}

interface OAuthState {
  authorizing: boolean;
  result: OAuthResult | null;
  error: Error | null;
}

interface StartOAuthParams {
  name: string;
  provider?: string;
  providerData?: Record<string, unknown>;
  [key: string]: unknown;
}

interface OAuthResponse {
  oauthUrl?: string;
  poll?: boolean;
  success?: boolean;
  [key: string]: unknown;
}

interface QueryParams {
  [key: string]: string;
}

interface WindowWithOAuth extends Window {
  onCompleteOauth?: (query: string, onComplete: () => void) => void;
}

const MAX_POLL_ATTEMPTS = 60;
const POLL_INTERVAL_MS = 5000;

function showOAuthWindow(
  url: string,
  payload: StartOAuthParams,
  poll = false,
  ajaxOptions?: Record<string, unknown>,
  pollTimeoutRef?: MutableRefObject<ReturnType<typeof setTimeout> | undefined>,
  isMountedRef?: MutableRefObject<boolean>
): Promise<QueryParams> {
  return new Promise((resolve, reject) => {
    const selfWindow = window as WindowWithOAuth;
    const newWindow = window.open(url);

    if (
      !newWindow ||
      newWindow.closed ||
      typeof newWindow.closed === 'undefined'
    ) {
      // A fake validation error to mimic a 400 response from the API.
      const error = Object.assign(
        new Error('Pop-ups are being blocked by your browser'),
        {
          status: 400,
          responseJSON: [
            {
              propertyName: payload.name,
              errorMessage: 'Pop-ups are being blocked by your browser',
            },
          ],
        }
      );

      return reject(error);
    }

    if (poll) {
      let pollAttempts = 0;

      const schedulePoll = () => {
        if (isMountedRef && !isMountedRef.current) {
          return;
        }

        const timeoutId = setTimeout(() => {
          pollAction();
        }, POLL_INTERVAL_MS);

        if (pollTimeoutRef) {
          pollTimeoutRef.current = timeoutId;
        }
      };

      const pollAction = () => {
        if (isMountedRef && !isMountedRef.current) {
          return;
        }

        pollAttempts += 1;

        requestAction({
          action: 'pollOAuth',
          queryParams: ajaxOptions,
          ...payload,
        })
          .then((response: OAuthResponse) => {
            if (isMountedRef && !isMountedRef.current) {
              return;
            }

            if (response.success) {
              resolve({});
            } else if (pollAttempts >= MAX_POLL_ATTEMPTS) {
              reject(new Error('OAuth authorization timed out'));
            } else {
              schedulePoll();
            }
          })
          .catch((error: unknown) => {
            reject(error);
          });
      };

      schedulePoll();
    } else {
      selfWindow.onCompleteOauth = function (
        query: string,
        onComplete: () => void
      ) {
        delete selfWindow.onCompleteOauth;

        const queryParams: Record<string, string> = {};
        const splitQuery = query.substring(1).split('&');

        splitQuery.forEach((param) => {
          if (param) {
            const paramSplit = param.split('=');
            queryParams[paramSplit[0]] = paramSplit[1];
          }
        });

        onComplete();
        resolve(queryParams);
      };
    }
  });
}

function executeIntermediateRequest(
  payload: Record<string, unknown>,
  ajaxOptions: Record<string, unknown>
): Promise<OAuthResponse> {
  return createAjaxRequest(ajaxOptions).request.then(
    (data: Record<string, unknown>) => {
      return requestAction({
        action: 'continueOAuth',
        queryParams: {
          ...data,
          callbackUrl,
        },
        ...payload,
      });
    }
  );
}

const useOAuth = () => {
  const pollTimeoutRef = useRef<ReturnType<typeof setTimeout>>();
  const isMountedRef = useRef(true);

  const [oAuthState, setOAuthState] = useState<OAuthState>({
    authorizing: false,
    result: null,
    error: null,
  });

  useEffect(() => {
    isMountedRef.current = true;

    return () => {
      isMountedRef.current = false;

      if (pollTimeoutRef.current) {
        // eslint-disable-next-line react-hooks/exhaustive-deps
        clearTimeout(pollTimeoutRef.current);
      }
    };
  }, []);

  const setOAuthValue = useCallback((values: Partial<OAuthState>) => {
    setOAuthState((prev) => ({ ...prev, ...values }));
  }, []);

  const resetOAuth = useCallback(() => {
    setOAuthState({
      authorizing: false,
      result: null,
      error: null,
    });
  }, []);

  const startOAuth = useCallback(
    async (params: StartOAuthParams) => {
      const { name, ...otherPayload } = params;

      const actionPayload = {
        action: 'startOAuth',
        queryParams: { callbackUrl },
        ...otherPayload,
      };

      setOAuthValue({ authorizing: true });

      try {
        let startResponse: OAuthResponse = {};

        const response = (await requestAction(actionPayload)) as OAuthResponse;
        startResponse = response;

        let queryParams: QueryParams | null = null;

        if (response.oauthUrl) {
          queryParams = await showOAuthWindow(response.oauthUrl, params);
        } else {
          const intermediateResponse = await executeIntermediateRequest(
            otherPayload,
            response // Pass the entire response as ajaxOptions
          );
          startResponse = intermediateResponse;

          if (!intermediateResponse.oauthUrl) {
            throw new Error('No OAuth URL received from intermediate request');
          }

          queryParams = await showOAuthWindow(
            intermediateResponse.oauthUrl,
            params,
            intermediateResponse.poll || false,
            intermediateResponse,
            pollTimeoutRef,
            isMountedRef
          );
        }

        const tokenResponse = await requestAction({
          action: 'getOAuthToken',
          queryParams: {
            ...startResponse,
            ...queryParams,
          },
          ...otherPayload,
        });

        setOAuthValue({
          authorizing: false,
          result: tokenResponse,
          error: null,
        });

        return tokenResponse;
      } catch (error) {
        const oAuthError = error as Error;
        setOAuthValue({
          authorizing: false,
          result: null,
          error: oAuthError,
        });

        throw error;
      }
    },
    [setOAuthValue]
  );

  return {
    ...oAuthState,
    startOAuth,
    setOAuthValue,
    resetOAuth,
  };
};

export default useOAuth;
