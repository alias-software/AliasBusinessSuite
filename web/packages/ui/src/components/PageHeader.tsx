import type { ReactNode } from "react";
import { cn } from "../cn";
import { ZelligeLattice } from "./Zellige";

export interface PageHeaderProps {
  /** Page title (translated), rendered as the page's `<h1>`. */
  readonly title: string;
  /** One line under the title, e.g. a count (translated). */
  readonly description?: ReactNode;
  /**
   * The description is not known yet (loading): its place is kept, so the actions below it do not move. Pass the
   * previous one meanwhile, as it may wrap; it is not shown, nor read by screen readers. Without it: one line.
   */
  readonly descriptionPending?: boolean;
  /** Page actions at the end side (e.g. Import, New account). */
  readonly actions?: ReactNode;
  readonly className?: string;
}

/**
 * Page title row (Médina). From the tablet width up: ink-navy title on the limestone page, actions at the
 * end. On mobile the header continues the ink band of the AppShell header (mockup B-mobile): it bleeds to
 * the content edges (use it as the first child of the AppShell content) and its tokens are re-mapped to
 * light-on-navy (`data-surface="ink-until-md"`), with the zellige lattice at the end edge.
 */
export function PageHeader({
  title,
  description,
  descriptionPending = false,
  actions,
  className,
}: PageHeaderProps) {
  return (
    <div
      data-surface="ink-until-md"
      className={cn(
        "max-md:under-scrollbar relative -mx-4 -mt-(--alias-shell-content-padding-block) mb-4 flex flex-col gap-4 overflow-hidden bg-surface px-4 pt-3 pb-6 text-fg",
        "md:mx-0 md:mt-0 md:mb-5 md:flex-row md:items-center md:overflow-visible md:bg-transparent md:p-0",
        className,
      )}
    >
      <ZelligeLattice className="absolute inset-y-0 end-0 h-full w-2/5 md:hidden" />
      <div className="relative min-w-0">
        <h1 className="text-2xl leading-9 font-bold tracking-tight text-fg-strong md:text-(length:--alias-page-title-size)">
          {title}
        </h1>
        {descriptionPending ? (
          <p aria-hidden="true" className="invisible mt-0.5 text-sm">
            {description ?? "\u00a0"}
          </p>
        ) : description ? (
          <p className="mt-0.5 text-sm text-fg-muted">{description}</p>
        ) : null}
      </div>
      {actions ? (
        <div className="relative flex flex-wrap items-center gap-2.5 md:ms-auto">{actions}</div>
      ) : null}
    </div>
  );
}
