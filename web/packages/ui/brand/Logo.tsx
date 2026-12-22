/**
 * ALIAS brand slot (ADR-0009, D-14). Until the owner supplies the logo this is a text wordmark: replace the
 * body of `Logo` with the supplied artwork (an inline SVG with `aria-hidden` and the same `className`
 * handling) and keep the export, so every product picks it up. Brand name: "ALIAS" only.
 */
import { cn } from "../src/cn";
import { archShapeClassName } from "../src/components/arch";

export const brandName = "ALIAS";

export interface LogoProps {
  readonly className?: string;
  /** Classes of the wordmark text, e.g. `hidden sm:inline` to keep only the mark on a phone (AppShell). */
  readonly wordmarkClassName?: string;
}

/**
 * Text wordmark "ALIAS" with the Médina mark: a sky arch holding an ink diamond (decorative; the text carries
 * the name). Designed for the ink header band; the arch is symmetric, so it does not mirror.
 */
export function Logo({ className, wordmarkClassName }: LogoProps) {
  return (
    <span
      className={cn(
        "inline-flex items-center gap-2.5 text-lg font-bold tracking-widest text-fg select-none",
        className,
      )}
    >
      <span
        aria-hidden="true"
        className={cn(
          "flex shrink-0 items-center justify-center bg-accent [--alias-arch-w:var(--alias-logo-mark-width)]",
          archShapeClassName,
        )}
      >
        <span className="size-2.5 rotate-45 bg-ink" />
      </span>
      <span className={wordmarkClassName}>{brandName}</span>
    </span>
  );
}
