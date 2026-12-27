import { useLayoutEffect, useRef, type RefObject } from "react";

/**
 * Keeps the height of a list while it loads again. The skeleton is shorter than most lists: without this, the page's
 * scrollbar goes and comes back at each load, and the whole page moves sideways twice. The first time, the height of
 * the window is reserved, as most lists scroll. Returns the ref for the element around the list.
 */
export function useSteadyHeight<T extends HTMLElement>(loading: boolean): RefObject<T | null> {
  const ref = useRef<T>(null);
  const last = useRef(0);
  // Before paint. Without dependencies: the list can also change while it is not loading.
  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) return;
    if (loading) {
      element.style.minHeight = last.current > 0 ? `${String(last.current)}px` : "100dvh";
    } else {
      element.style.minHeight = "";
      last.current = element.offsetHeight;
    }
  });
  return ref;
}
