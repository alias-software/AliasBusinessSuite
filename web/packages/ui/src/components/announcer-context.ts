import { createContext, useContext } from "react";

/**
 * Announces a message in the app's persistent polite live region ("" clears it). Returns a function that
 * clears the message only while it is still the current one, so a view that unmounts never wipes another
 * view's newer message (use it as the cleanup of an effect).
 */
export type Announce = (message: string) => () => void;

/**
 * Delay before a live-region text is set: never in the same frame as a clear or as the insertion of the
 * region, so screen readers notice the change.
 */
export const announceDelayMs = 50;

export const AnnouncerContext = createContext<Announce | undefined>(undefined);

/** The announcer of the nearest `AnnouncerProvider`, or `undefined` outside one. */
export function useAnnounce(): Announce | undefined {
  return useContext(AnnouncerContext);
}
