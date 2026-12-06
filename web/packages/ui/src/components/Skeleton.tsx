import { useTranslation } from "@alias/i18n";
import { useEffect } from "react";
import { cn } from "../cn";
import { useAnnounce } from "./announcer-context";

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

/**
 * Loading state of a view: skeleton lines; the loading text is announced through the app's persistent
 * live region (AnnouncerProvider, part of AppShell) and cleared when loading ends, unless another view
 * has announced since. Outside a provider the
 * text is only available as visually hidden content.
 */
export function LoadingState({ label, lines = 3, className }: LoadingStateProps) {
  const { t } = useTranslation("ui");
  const announce = useAnnounce();
  const text = label ?? t("loading.label");
  // The returned cleanup clears the message only if it is still this one (another view may have
  // announced since).
  useEffect(() => announce?.(text), [announce, text]);
  return (
    <div className={cn("flex flex-col gap-3", className)}>
      <span className="sr-only">{text}</span>
      {Array.from({ length: lines }, (_, index) => (
        <Skeleton key={index} className={cn("h-4", index === lines - 1 ? "w-2/3" : "w-full")} />
      ))}
    </div>
  );
}
