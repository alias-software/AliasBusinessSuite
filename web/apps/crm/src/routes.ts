import { createContext, useCallback, useContext, type MouseEvent } from "react";

// Minimal client-side routing over the History API (four routes in M1; no router dependency). Paths are
// app-defined only (review S5): links never take an href from API data, only ids that are encoded here.

export type Route =
  | { readonly name: "accounts" }
  | { readonly name: "account-new" }
  | { readonly name: "account"; readonly id: string }
  | { readonly name: "home" }
  | { readonly name: "not-found" };

export const paths = {
  accounts: "/accounts",
  newAccount: "/accounts/new",
  account: (id: string) => `/accounts/${encodeURIComponent(id)}`,
} as const;

const uuidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function parseRoute(pathname: string): Route {
  const path = pathname.length > 1 ? pathname.replace(/\/+$/, "") : pathname;
  if (path === "/" || path === "") return { name: "home" };
  if (path === paths.accounts) return { name: "accounts" };
  if (path === paths.newAccount) return { name: "account-new" };
  const match = /^\/accounts\/([^/]+)$/.exec(path);
  if (match?.[1]) {
    let id: string;
    try {
      id = decodeURIComponent(match[1]);
    } catch {
      // Bad percent-encoding (e.g. `/accounts/%`): an unknown page, not a crash (review M1/S7).
      return { name: "not-found" };
    }
    // Only well-formed ids reach the API; anything else is an unknown page.
    if (uuidPattern.test(id)) return { name: "account", id };
  }
  return { name: "not-found" };
}

const navigationEvent = "alias:navigate";

export function subscribe(onChange: () => void): () => void {
  window.addEventListener("popstate", onChange);
  window.addEventListener(navigationEvent, onChange);
  return () => {
    window.removeEventListener("popstate", onChange);
    window.removeEventListener(navigationEvent, onChange);
  };
}

export const locationSnapshot = () => `${window.location.pathname}${window.location.search}`;

/** Moves to an app path (same origin only). `replace` keeps the history length (search, redirects). */
export function navigate(to: string, { replace = false }: { readonly replace?: boolean } = {}) {
  // `\` is rejected too: browsers read `/\host` as `//host` (another origin), as `apiPath` does (T08-S2).
  if (!to.startsWith("/") || to.startsWith("//") || to.includes("\\")) {
    throw new Error(`Not an app path: ${to}`);
  }
  if (replace) window.history.replaceState(null, "", to);
  else window.history.pushState(null, "", to);
  window.dispatchEvent(new Event(navigationEvent));
}

export interface RouterValue {
  readonly route: Route;
  readonly pathname: string;
  readonly query: URLSearchParams;
  readonly navigate: typeof navigate;
}

export const RouterContext = createContext<RouterValue | undefined>(undefined);

export function useRouter(): RouterValue {
  const value = useContext(RouterContext);
  if (!value) throw new Error("useRouter must be used inside <RouterProvider>.");
  return value;
}

/** Handles a click on an app link: client-side navigation unless the user asked for a new tab/window. */
export function useLinkHandler() {
  return useCallback((event: MouseEvent<HTMLAnchorElement>, to: string) => {
    if (
      event.defaultPrevented ||
      event.button !== 0 ||
      event.metaKey ||
      event.ctrlKey ||
      event.shiftKey ||
      event.altKey
    ) {
      return;
    }
    event.preventDefault();
    navigate(to);
  }, []);
}
