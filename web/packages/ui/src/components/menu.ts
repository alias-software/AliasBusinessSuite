// Shared classes and settings of the dropdown menus (company and language switchers, user menu).
// Reflow (WCAG 1.4.10, QA round 5 D1): the menu never exceeds the space Radix measures between the trigger
// and the viewport edge (320 × 200 CSS px = 400 % zoom); its items scroll and focus scrolls them into view.
// Margin: a menu wider than the space at its trigger is moved, and stops `menuCollisionPadding` px from the screen
// edge (T08 N5-a): the padding of the header, so a menu under the last control stays aligned with it.
// Width: `--alias-menu-max-width` (= min(viewport − gap, 20rem)); long item text wraps (D2).
export const menuCollisionPadding = 12;

export const menuContentClassName =
  "z-50 min-w-(--alias-menu-min-width) max-w-(--alias-menu-max-width) max-h-(--radix-dropdown-menu-content-available-height) " +
  "overflow-y-auto overscroll-contain rounded-container border border-border bg-surface p-1.5 text-fg " +
  "shadow-overlay";

export const menuLabelClassName = "px-2.5 pt-1.5 pb-1 text-xs font-semibold text-fg-muted";

// Menu items keep the global focus ring (inset so it is not clipped) in addition to the highlight.
export const menuItemClassName =
  "flex min-h-10 cursor-default items-center gap-2.5 rounded-control px-2.5 text-sm text-fg select-none " +
  "-outline-offset-2 data-highlighted:bg-surface-sunken data-[state=checked]:font-semibold " +
  "data-disabled:pointer-events-none data-disabled:opacity-60";
