import {
  ApiError,
  createApiClient,
  isApiError,
  type FetchLike,
  type Membership,
} from "@alias/api-client";
import { useLocale } from "@alias/i18n";
import { useCallback, useEffect, useLayoutEffect, useMemo, useState, type ReactNode } from "react";
import { SessionContext, type SessionState, type SessionValue } from "./session-context";

export interface SessionProviderProps {
  /** Transport of the API client (default: the browser's `fetch`; tests and the dev mock pass a fake). */
  readonly fetch?: FetchLike | undefined;
  readonly children: ReactNode;
}

// The active company is a display preference, remembered per user on this browser (like the density):
// an opaque company id under an opaque user id — never a token, credential or personal data (ADR-0005).
// The server validates the company against the user's memberships on every request (X-Alias-Company).
const companyKey = (userId: string) => `alias.crm.company:${userId}`;

function readCompany(userId: string): string | undefined {
  try {
    return window.localStorage.getItem(companyKey(userId)) ?? undefined;
  } catch {
    return undefined;
  }
}

function writeCompany(userId: string, companyId: string): void {
  try {
    window.localStorage.setItem(companyKey(userId), companyId);
  } catch {
    // Not remembered; the choice still applies until the page is reloaded.
  }
}

/** Explicit sign-out forgets the company choice (review T08-S1); the density preference stays. */
function forgetCompany(userId: string): void {
  try {
    window.localStorage.removeItem(companyKey(userId));
  } catch {
    // Storage unavailable: nothing was stored.
  }
}

function toApiError(error: unknown): ApiError {
  return isApiError(error) ? error : new ApiError("server", { cause: error });
}

/**
 * Session of the signed-in user (cookie session, ADR-0005): probes `/auth/me` at start, signs in and out,
 * switches to "expired" when any request gets 401, and holds the active company whose id is sent as
 * `X-Alias-Company` (in memory in the API client).
 */
export function SessionProvider({ fetch, children }: SessionProviderProps) {
  const { locale } = useLocale();
  // 401 listeners: the client is created once; the provider subscribes in an effect.
  const [{ api, expiredListeners }] = useState(() => {
    const listeners = new Set<() => void>();
    return {
      expiredListeners: listeners,
      api: createApiClient({
        ...(fetch ? { fetch } : {}),
        onUnauthenticated: () => {
          for (const listener of listeners) listener();
        },
      }),
    };
  });
  const [state, setState] = useState<SessionState>({ status: "checking" });
  const [probe, setProbe] = useState(0);
  const [selected, setSelected] = useState<string | undefined>();

  useEffect(() => {
    const expire = () => {
      setState((current) =>
        current.status === "signed-in" ? { status: "signed-out", reason: "expired" } : current,
      );
    };
    expiredListeners.add(expire);
    return () => {
      expiredListeners.delete(expire);
    };
  }, [expiredListeners]);

  useEffect(() => {
    const controller = new AbortController();
    api.me({ probe: true, signal: controller.signal }).then(
      (me) => {
        setState({ status: "signed-in", me });
      },
      (error: unknown) => {
        if (controller.signal.aborted) return;
        const apiError = toApiError(error);
        setState(
          apiError.kind === "unauthenticated"
            ? { status: "signed-out" }
            : { status: "unreachable", error: apiError },
        );
      },
    );
    return () => {
      controller.abort();
    };
  }, [api, probe]);

  const me = state.status === "signed-in" ? state.me : undefined;
  const memberships = useMemo<readonly Membership[]>(() => {
    const collator = new Intl.Collator(locale);
    return [...(me?.memberships ?? [])].sort((a, b) =>
      collator.compare(a.companyName, b.companyName),
    );
  }, [me, locale]);
  const userId = me?.user.id;
  const preferred = selected ?? (userId ? readCompany(userId) : undefined);
  const activeCompany =
    memberships.find((membership) => membership.companyId === preferred) ?? memberships[0];
  const activeCompanyId = activeCompany?.companyId;

  // Before any child effect (data requests run in effects after this layout effect).
  useLayoutEffect(() => {
    api.setCompany(activeCompanyId);
  }, [api, activeCompanyId]);

  const signIn = useCallback(
    async (userName: string, password: string) => {
      await api.login({ userName, password });
      const signedIn = await api.me();
      setSelected(undefined);
      setState({ status: "signed-in", me: signedIn });
    },
    [api],
  );

  const signOut = useCallback(async () => {
    try {
      await api.logout();
    } catch (error) {
      // Already signed out on the server (expired, revoked): nothing left to end.
      if (!isApiError(error) || error.kind !== "unauthenticated") throw error;
    }
    if (userId) forgetCompany(userId);
    setSelected(undefined);
    setState({ status: "signed-out", reason: "signed-out" });
  }, [api, userId]);

  const retry = useCallback(() => {
    setState({ status: "checking" });
    setProbe((count) => count + 1);
  }, []);

  const selectCompany = useCallback(
    (companyId: string) => {
      if (!memberships.some((membership) => membership.companyId === companyId)) return;
      setSelected(companyId);
      if (userId) writeCompany(userId, companyId);
    },
    [memberships, userId],
  );

  const value = useMemo<SessionValue>(
    () => ({
      state,
      api,
      signIn,
      signOut,
      retry,
      activeCompany,
      selectCompany,
      can: (permission) => activeCompany?.permissions.includes(permission) ?? false,
    }),
    [state, api, signIn, signOut, retry, activeCompany, selectCompany],
  );

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}
