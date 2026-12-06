import { useMemo, useSyncExternalStore, type AnchorHTMLAttributes, type ReactNode } from "react";
import {
  locationSnapshot,
  navigate,
  parseRoute,
  RouterContext,
  subscribe,
  useLinkHandler,
  type RouterValue,
} from "./routes";

/** Provides the current route from `window.location` (History API). */
export function RouterProvider({ children }: { readonly children: ReactNode }) {
  const location = useSyncExternalStore(subscribe, locationSnapshot, locationSnapshot);
  const value = useMemo<RouterValue>(() => {
    const url = new URL(location, "http://app.invalid");
    return {
      route: parseRoute(url.pathname),
      pathname: url.pathname,
      query: url.searchParams,
      navigate,
    };
  }, [location]);
  return <RouterContext.Provider value={value}>{children}</RouterContext.Provider>;
}

export interface LinkProps extends Omit<AnchorHTMLAttributes<HTMLAnchorElement>, "href"> {
  readonly to: string;
}

/** An app link: a real `<a href>` (open in a new tab works) with client-side navigation. */
export function Link({ to, onClick, children, ...props }: LinkProps) {
  const handle = useLinkHandler();
  return (
    <a
      href={to}
      onClick={(event) => {
        onClick?.(event);
        handle(event, to);
      }}
      {...props}
    >
      {children}
    </a>
  );
}
