import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { AnnouncerContext, type Announce } from "./announcer-context";

export interface AnnouncerProviderProps {
  readonly children: ReactNode;
}

/**
 * One persistent, visually hidden polite live region for the whole app. Screen readers announce changes
 * of a region that already exists, not regions inserted together with their text, so loading and result
 * messages of views that mount and unmount (LoadingState, EmptyState `announce`) go through it.
 * AppShell includes it; wrap other roots (e.g. the login page) yourself.
 */
export function AnnouncerProvider({ children }: AnnouncerProviderProps) {
  const [message, setMessage] = useState("");
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  const announce = useCallback<Announce>((text) => {
    clearTimeout(timer.current);
    // Clear first, then set on the next tick: the same text twice is announced twice.
    setMessage("");
    if (text) {
      timer.current = setTimeout(() => {
        setMessage(text);
      }, 50);
    }
  }, []);
  useEffect(
    () => () => {
      clearTimeout(timer.current);
    },
    [],
  );
  const value = useMemo(() => announce, [announce]);

  return (
    <AnnouncerContext.Provider value={value}>
      {children}
      <div
        role="status"
        aria-live="polite"
        aria-atomic="true"
        className="sr-only"
        data-alias-announcer=""
      >
        {message}
      </div>
    </AnnouncerContext.Provider>
  );
}
