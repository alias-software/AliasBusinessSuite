import { useLayoutEffect, useRef, type RefObject } from "react";

/**
 * Keeps the height of a list while it loads. The skeleton is shorter than most lists: without this, the page's
 * scrollbar goes and comes back at each load, and the whole page moves sideways twice. A list seen before (`key`, e.g.
 * page 1 after "Back") gets its own height, so the browser can restore the scroll position; another one gets the height
 * of the last list, and the first one the height of the window, as most lists scroll. Returns the ref for the element
 * around the list.
 */
export function useSteadyHeight<T extends HTMLElement>(
  key: string,
  loading: boolean,
): RefObject<T | null> {
  const ref = useRef<T>(null);
  const heights = useRef(new Map<string, number>());
  const last = useRef(0);
  // Before paint. Without dependencies: the list can also change while it is not loading.
  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) return;
    if (loading) {
      const height = heights.current.get(key) ?? last.current;
      element.style.minHeight = height > 0 ? `${String(height)}px` : "100dvh";
    } else {
      element.style.minHeight = "";
      last.current = element.offsetHeight;
      heights.current.set(key, last.current);
    }
  });
  return ref;
}
