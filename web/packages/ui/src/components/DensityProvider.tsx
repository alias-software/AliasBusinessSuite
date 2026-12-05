import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import {
  defaultDensity as fallbackDensity,
  DensityContext,
  densityStorageKey,
  isDensity,
  type Density,
  type DensityContextValue,
} from "./density-context";

export interface DensityProviderProps {
  /**
   * Opaque internal id of the signed-in user (the user record's id/UUID from the API): the choice is
   * remembered per user on this browser. It becomes part of a `localStorage` key, readable by any script on
   * the origin, so it must never be an e-mail address, login name or any other personal data (review SR-1).
   * Without it (before sign-in) one choice is kept for the browser. The value stored is a display
   * preference only — never a token.
   */
  readonly userId?: string | undefined;
  /** Density when the user has not chosen one yet (default "comfortable"). */
  readonly defaultDensity?: Density;
  /**
   * Also set `data-density` on `<html>` (default true), so overlays portalled outside the shell (drawers,
   * menus) follow the density.
   */
  readonly syncDocument?: boolean;
  readonly children: ReactNode;
}

// Storage can be missing or throw (server rendering, privacy mode, quota, enterprise policy): the
// preference then lasts for the session only.
function readStored(key: string): Density | undefined {
  try {
    const value = window.localStorage.getItem(key);
    return isDensity(value) ? value : undefined;
  } catch {
    return undefined;
  }
}

function writeStored(key: string, density: Density): void {
  try {
    window.localStorage.setItem(key, density);
  } catch {
    // Not persisted; the choice still applies until the page is reloaded.
  }
}

/**
 * Provides the interface density (comfortable / compact) and remembers each user's choice in the browser
 * (no server-side profile yet, T07b+). Components read it through CSS: AppShell sets `data-density` and the
 * compact block of tokens.css re-maps the row, control and spacing tokens.
 */
export function DensityProvider({
  userId,
  defaultDensity = fallbackDensity,
  syncDocument = true,
  children,
}: DensityProviderProps) {
  const key = densityStorageKey(userId);
  const [state, setState] = useState(() => ({
    key,
    density: readStored(key) ?? defaultDensity,
  }));
  // Another user signed in: load that user's choice (state derived from the key during render).
  let current = state;
  if (state.key !== key) {
    current = { key, density: readStored(key) ?? defaultDensity };
    setState(current);
  }
  const { density } = current;

  const setDensity = useCallback(
    (next: Density) => {
      setState({ key, density: next });
      writeStored(key, next);
    },
    [key],
  );

  useEffect(() => {
    if (!syncDocument) return undefined;
    const root = document.documentElement;
    root.dataset["density"] = density;
    return () => {
      delete root.dataset["density"];
    };
  }, [syncDocument, density]);

  const value = useMemo<DensityContextValue>(
    () => ({ density, setDensity }),
    [density, setDensity],
  );
  return <DensityContext.Provider value={value}>{children}</DensityContext.Provider>;
}
