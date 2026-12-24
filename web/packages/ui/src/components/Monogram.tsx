import { Building2, UserRound } from "lucide-react";
import { cn } from "../cn";
import { archShapeClassName } from "./arch";
import { initialsOf } from "./initials";

export type MonogramSize = "sm" | "md" | "lg";

export interface MonogramProps {
  /** Name the initials are taken from (data, e.g. a company or a person). */
  readonly name: string;
  /** Explicit initials (default: computed from `name`). */
  readonly initials?: string;
  /** "arch" for organisations (Médina), "round" for people. */
  readonly shape?: "arch" | "round";
  /** sm: table rows; md: cards, user menu; lg: record headers. */
  readonly size?: MonogramSize;
  /** "sand" (default) or "ink" (emphasis, e.g. the selected record). */
  readonly tone?: "sand" | "ink";
  readonly className?: string;
}

const sizeClasses: Record<MonogramSize, string> = {
  sm: "[--alias-arch-w:var(--alias-monogram-sm)] text-(length:--alias-monogram-sm-font)",
  md: "[--alias-arch-w:var(--alias-monogram-md)] text-(length:--alias-monogram-md-font)",
  lg: "[--alias-arch-w:var(--alias-monogram-lg)] text-(length:--alias-monogram-lg-font)",
};

const toneClasses = {
  sand: "bg-monogram text-on-monogram",
  ink: "bg-ink text-on-ink",
} as const;

/**
 * Initials of an organisation (arch, Médina motif) or a person (round). Decorative: the name is always shown
 * next to it, so the monogram is hidden from assistive technology. A name without a letter or digit has no
 * initials: the shape then shows a building (arch) or a person (round) icon, never an empty shape (round 5
 * L-3).
 */
export function Monogram({
  name,
  initials,
  shape = "arch",
  size = "sm",
  tone = "sand",
  className,
}: MonogramProps) {
  const text = initials ?? initialsOf(name);
  const Icon = shape === "arch" ? Building2 : UserRound;
  return (
    <span
      aria-hidden="true"
      data-slot="monogram"
      dir="auto"
      className={cn(
        "inline-flex shrink-0 items-center justify-center leading-none font-bold tracking-wide select-none",
        sizeClasses[size],
        shape === "arch" ? archShapeClassName : "size-(--alias-arch-w) rounded-full",
        toneClasses[tone],
        className,
      )}
    >
      {text === "" ? <Icon aria-hidden="true" className="h-auto w-1/2 shrink-0" /> : text}
    </span>
  );
}
