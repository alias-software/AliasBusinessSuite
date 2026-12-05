import { createContext, useContext } from "react";

/** Row and control density of the interface (owner decision D-26): Médina comfortable rows by default. */
export const densities = ["comfortable", "compact"] as const;

export type Density = (typeof densities)[number];

export const defaultDensity: Density = "comfortable";

export interface DensityContextValue {
  readonly density: Density;
  /** Changes the density and remembers it for the current user (see DensityProvider). */
  readonly setDensity: (density: Density) => void;
}

export const DensityContext = createContext<DensityContextValue | undefined>(undefined);

export function isDensity(value: unknown): value is Density {
  return typeof value === "string" && (densities as readonly string[]).includes(value);
}

/**
 * Storage key of the density preference: one per user id, or one per browser before sign-in. `userId` is an
 * opaque internal id, never an e-mail or login (see DensityProvider).
 */
export function densityStorageKey(userId?: string): string {
  return userId ? `alias.ui.density:${userId}` : "alias.ui.density";
}

/** Current density and its setter (inside `DensityProvider`). */
export function useDensity(): DensityContextValue {
  const value = useContext(DensityContext);
  if (!value) {
    throw new Error("useDensity must be used inside <DensityProvider>.");
  }
  return value;
}

/** Current density, or the default outside a `DensityProvider` (components that only read it). */
export function useDensityValue(): Density {
  return useContext(DensityContext)?.density ?? defaultDensity;
}
