import { ApiError, isApiError } from "@alias/api-client";
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";

export type ResourceState<T> =
  | { readonly status: "loading" }
  | { readonly status: "success"; readonly data: T }
  | { readonly status: "error"; readonly error: ApiError };

export interface Resource<T> {
  readonly state: ResourceState<T>;
  /** Loads again (retry after an error, refresh after a change). */
  readonly reload: () => void;
}

const loading = { status: "loading" } as const;

/**
 * Loads one API resource for a key (e.g. the list query): loading → success | error, a new request when
 * the key changes or `reload()` is called, the previous request aborted. Errors are `ApiError`s.
 */
export function useResource<T>(
  key: string,
  load: (signal: AbortSignal) => Promise<T>,
): Resource<T> {
  const [nonce, setNonce] = useState(0);
  const requestKey = `${String(nonce)}:${key}`;
  const [result, setResult] = useState<{ readonly key: string; readonly state: ResourceState<T> }>({
    key: "",
    state: loading,
  });
  const loader = useRef(load);
  useLayoutEffect(() => {
    loader.current = load;
  });

  useEffect(() => {
    const controller = new AbortController();
    loader.current(controller.signal).then(
      (data) => {
        if (!controller.signal.aborted)
          setResult({ key: requestKey, state: { status: "success", data } });
      },
      (error: unknown) => {
        if (controller.signal.aborted) return;
        const apiError = isApiError(error) ? error : new ApiError("server", { cause: error });
        setResult({ key: requestKey, state: { status: "error", error: apiError } });
      },
    );
    return () => {
      controller.abort();
    };
  }, [requestKey]);

  const reload = useCallback(() => {
    setNonce((value) => value + 1);
  }, []);
  return { state: result.key === requestKey ? result.state : loading, reload };
}
