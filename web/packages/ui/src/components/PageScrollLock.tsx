import { useEffect } from "react";

const lockAttribute = "data-scroll-locked";
const spaceProperties = {
  left: "--alias-scrollbar-space-left",
  right: "--alias-scrollbar-space-right",
} as const;

/** Width of the page's scrollbar at each side of the window (0 for overlay scrollbars and short pages). */
function scrollbarSpace(): { readonly left: number; readonly right: number } {
  const { documentElement: root, body } = document;
  // The lock has just hidden the scrollbar. An inline `!important` wins over every rule: shown again for the
  // measurement only, nothing is painted in between.
  body.style.setProperty("overflow", "visible", "important");
  const total = Math.max(0, window.innerWidth - root.clientWidth);
  // Some browsers put the scrollbar on the left in Arabic.
  const left = Math.min(total, Math.max(0, root.getBoundingClientRect().left));
  body.style.removeProperty("overflow");
  return { left, right: total - left };
}

/**
 * Keeps the page still while a sheet or a dialog locks its scroll. Radix marks the body, the scrollbar
 * goes (base.css), and this publishes the space it took, so the page keeps its width: base.css pads the body and
 * `under-scrollbar` continues the full-width bands below. No space is reserved the rest of the time, so no strip is
 * visible beside the header. Render once, at the root of the app. Without it the scroll is still locked, but the
 * page widens by the scrollbar.
 */
export function PageScrollLock() {
  useEffect(() => {
    const { documentElement: root, body } = document;
    let locked = false;
    const clear = () => {
      root.style.removeProperty(spaceProperties.left);
      root.style.removeProperty(spaceProperties.right);
    };
    const update = () => {
      const next = body.hasAttribute(lockAttribute);
      // A dialog over a sheet: the scrollbar is already gone.
      if (next === locked) return;
      locked = next;
      if (!locked) {
        clear();
        return;
      }
      const space = scrollbarSpace();
      root.style.setProperty(spaceProperties.left, `${String(space.left)}px`);
      root.style.setProperty(spaceProperties.right, `${String(space.right)}px`);
    };
    update();
    // Runs before the next paint.
    const observer = new MutationObserver(update);
    observer.observe(body, { attributes: true, attributeFilter: [lockAttribute] });
    return () => {
      observer.disconnect();
      clear();
    };
  }, []);
  return null;
}
