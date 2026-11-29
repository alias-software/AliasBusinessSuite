import { createContext, useContext } from "react";

/** Announces a message in the app's persistent polite live region ("" clears it). */
export type Announce = (message: string) => void;

export const AnnouncerContext = createContext<Announce | undefined>(undefined);

/** The announcer of the nearest `AnnouncerProvider`, or `undefined` outside one. */
export function useAnnounce(): Announce | undefined {
  return useContext(AnnouncerContext);
}
