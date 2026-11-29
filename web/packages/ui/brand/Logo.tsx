/**
 * ALIAS brand slot (ADR-0009, D-14). Until the owner supplies the logo this is a text wordmark: replace the
 * body of `Logo` with the supplied artwork (an inline SVG with `aria-hidden` and the same `className`
 * handling) and keep the export, so every product picks it up. Brand name: "ALIAS" only.
 */
import { cn } from "../src/cn";

export const brandName = "ALIAS";

export interface LogoProps {
  readonly className?: string;
}

/** Text wordmark "ALIAS" with the sky-blue accent mark (decorative; the text carries the name). */
export function Logo({ className }: LogoProps) {
  return (
    <span
      className={cn(
        "inline-flex items-center gap-2 font-semibold tracking-widest text-fg select-none",
        className,
      )}
    >
      <span aria-hidden="true" className="size-2.5 rotate-45 bg-accent" />
      <span>ALIAS</span>
    </span>
  );
}
