import { useTranslation } from "@alias/i18n";
import { cn } from "../cn";

export interface SkeletonProps {
  /** Size and shape with utilities, e.g. "h-4 w-32". */
  readonly className?: string;
}

/** Placeholder block shown while content loads (hidden from assistive technology). */
export function Skeleton({ className }: SkeletonProps) {
  return (
    <div
      aria-hidden="true"
      className={cn("animate-pulse rounded-control bg-surface-sunken", className)}
    />
  );
}

export interface LoadingStateProps {
  /** Announced text (translated); default "Loading…". */
  readonly label?: string;
  /** Number of skeleton lines (default 3). */
  readonly lines?: number;
  readonly className?: string;
}

/** Loading state of a view: skeleton lines plus a polite status message for screen readers. */
export function LoadingState({ label, lines = 3, className }: LoadingStateProps) {
  const { t } = useTranslation("ui");
  return (
    <div role="status" aria-live="polite" className={cn("flex flex-col gap-3", className)}>
      <span className="sr-only">{label ?? t("loading.label")}</span>
      {Array.from({ length: lines }, (_, index) => (
        <Skeleton key={index} className={cn("h-4", index === lines - 1 ? "w-2/3" : "w-full")} />
      ))}
    </div>
  );
}
