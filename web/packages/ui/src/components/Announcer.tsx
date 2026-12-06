import { useLocale } from "@alias/i18n";
import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { AnnouncerContext, announceDelayMs, type Announce } from "./announcer-context";

export interface AnnouncerProviderProps {
  readonly children: ReactNode;
}

/**
 * One persistent, visually hidden polite live region for the whole app. Screen readers announce changes
 * of a region that already exists, not regions inserted together with their text, so loading and result
 * messages of views that mount and unmount (LoadingState, EmptyState `announce`) go through it.
 * AppShell includes it; wrap other roots (e.g. the login page) yourself.
 *
 * The region is portalled to `document.body`, outside the app root: modal dialogs and drawers mark the
 * rest of the page `aria-hidden`, and a region inside a hidden subtree would not be announced (review N1).
 * Being outside any app wrapper, it carries `lang` and `dir` of the current locale itself, so it must be
 * rendered inside `I18nProvider` (as every ALIAS UI component).
 *
 * Client-only: the ALIAS apps are single-page apps mounted with `createRoot`. Without a `document` (server
 * rendering) the region is rendered inline instead, which would not hydrate to the portal; do not
 * server-render or hydrate it.
 */
export function AnnouncerProvider({ children }: AnnouncerProviderProps) {
  const { locale, direction } = useLocale();
  const [message, setMessage] = useState("");
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  // Identifies the current announcement, so a stale clear (review R2-1) does nothing.
  const current = useRef(0);

  const announce = useCallback<Announce>((text) => {
    clearTimeout(timer.current);
    current.current += 1;
    const id = current.current;
    // Clear first, then set on the next tick: the same text twice is announced twice.
    setMessage("");
    if (text) {
      timer.current = setTimeout(() => {
        setMessage(text);
      }, announceDelayMs);
    }
    return () => {
      if (current.current !== id) return;
      clearTimeout(timer.current);
      current.current += 1;
      setMessage("");
    };
  }, []);
  useEffect(
    () => () => {
      clearTimeout(timer.current);
    },
    [],
  );

  const region = (
    <div
      role="status"
      aria-live="polite"
      aria-atomic="true"
      className="sr-only"
      data-alias-announcer=""
      lang={locale}
      dir={direction}
    >
      {message}
    </div>
  );
  return (
    <AnnouncerContext.Provider value={announce}>
      {children}
      {typeof document === "undefined" ? region : createPortal(region, document.body)}
    </AnnouncerContext.Provider>
  );
}
