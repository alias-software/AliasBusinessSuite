// Shared classes of the dropdown menus (language and company switchers).
export const menuContentClassName =
  "z-50 min-w-56 max-w-[min(calc(100vw_-_var(--alias-overlay-viewport-gap)),var(--alias-dialog-width))] rounded-container border border-border bg-surface p-1.5 text-fg shadow-overlay";

export const menuLabelClassName = "px-2.5 pt-1.5 pb-1 text-xs font-semibold text-fg-muted";

// Menu items keep the global focus ring (inset so it is not clipped) in addition to the highlight.
export const menuItemClassName =
  "flex min-h-10 cursor-default items-center gap-2.5 rounded-control px-2.5 text-sm text-fg select-none " +
  "-outline-offset-2 data-highlighted:bg-surface-sunken data-[state=checked]:font-semibold " +
  "data-disabled:pointer-events-none data-disabled:opacity-60";
