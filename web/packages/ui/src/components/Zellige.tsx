import { useId } from "react";
import { cn } from "../cn";

// Médina zellige motifs (decorative, aria-hidden). Used only at the edges of the interface — the ink header
// band, the mobile page header, the drawer's top strip — never behind data. Both tiles are symmetric, so they
// need no mirroring; the lattice's fade runs from the start side and is mirrored in right-to-left layouts.

function patternId(prefix: string, reactId: string): string {
  return `${prefix}-${reactId.replace(/[^\w-]/g, "")}`;
}

export interface ZelligeProps {
  readonly className?: string;
}

/**
 * Eight-point lattice (square + diamond + corner lines, 40 px tile) drawn in the current colour, fading in
 * from the start side. Size and position it with classes (e.g. `absolute inset-y-0 end-0 w-…`).
 */
export function ZelligeLattice({ className }: ZelligeProps) {
  const id = patternId("alias-zellige", useId());
  return (
    <svg
      aria-hidden="true"
      focusable="false"
      className={cn("pointer-events-none text-ink-pattern rtl:-scale-x-100", className)}
    >
      <defs>
        <pattern id={id} width="40" height="40" patternUnits="userSpaceOnUse">
          <g fill="none" stroke="currentColor" strokeWidth="1">
            <polygon points="12,12 28,12 28,28 12,28" />
            <polygon points="20,8.7 31.3,20 20,31.3 8.7,20" />
            <path d="M0 0 L8.7 8.7 M40 0 L31.3 8.7 M0 40 L8.7 31.3 M40 40 L31.3 31.3" />
          </g>
        </pattern>
        <linearGradient id={`${id}-fade`} x1="0" x2="1" y1="0" y2="0">
          <stop offset="0" stopColor="white" stopOpacity="0" />
          <stop offset="0.35" stopColor="white" stopOpacity="1" />
        </linearGradient>
        <mask id={`${id}-mask`}>
          <rect width="100%" height="100%" fill={`url(#${id}-fade)`} />
        </mask>
      </defs>
      <rect width="100%" height="100%" fill={`url(#${id})`} mask={`url(#${id}-mask)`} />
    </svg>
  );
}

/** Thin band of diamonds on ink (top edge of drawers): accent diamonds between muted half-diamonds. */
export function ZelligeStrip({ className }: ZelligeProps) {
  const id = patternId("alias-zellige-strip", useId());
  return (
    <svg
      aria-hidden="true"
      focusable="false"
      className={cn("pointer-events-none block h-2.5 w-full shrink-0", className)}
    >
      <defs>
        <pattern id={id} width="20" height="10" patternUnits="userSpaceOnUse">
          <rect width="20" height="10" className="fill-ink" />
          <polygon points="10,1 14,5 10,9 6,5" className="fill-accent" />
          <polygon points="0,1 4,5 0,9 -4,5" className="fill-ink-pattern-strong" />
          <polygon points="20,1 24,5 20,9 16,5" className="fill-ink-pattern-strong" />
        </pattern>
      </defs>
      <rect width="100%" height="100%" fill={`url(#${id})`} />
    </svg>
  );
}
