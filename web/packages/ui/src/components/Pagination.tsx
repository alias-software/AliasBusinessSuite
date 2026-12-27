import { useFormatters, useTranslation } from "@alias/i18n";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { useEffect, useRef } from "react";
import { cn } from "../cn";
import { useAnnounce } from "./announcer-context";
import { Button } from "./Button";

export interface PaginationProps {
  /** Current page, 1-based. */
  readonly page: number;
  readonly pageCount: number;
  readonly onPageChange: (page: number) => void;
  /** Total number of items; with `pageSize`, shows "21–40 of 135". */
  readonly total?: number;
  readonly pageSize?: number;
  /**
   * Announces the page when the component appears: for a list that removes its pagination while the next page loads.
   * A page that changes while the component stays is always announced.
   */
  readonly announce?: boolean;
  readonly className?: string;
}

/**
 * Previous/next pagination for server-paged lists. Numbers use the locale formatting; the chevrons mirror
 * in right-to-left layouts (previous points to the right in Arabic). At the first/last page the button
 * stays focusable (`aria-disabled`) so focus never drops out of the navigation.
 */
export function Pagination({
  page,
  pageCount,
  onPageChange,
  total,
  pageSize,
  announce: announceOnMount = false,
  className,
}: PaginationProps) {
  const { t } = useTranslation("ui");
  const format = useFormatters();
  const safeCount = Math.max(pageCount, 1);
  const current = Math.min(Math.max(page, 1), safeCount);
  const range =
    total !== undefined && pageSize !== undefined && total > 0
      ? t("pagination.range", {
          from: format.number((current - 1) * pageSize + 1),
          to: format.number(Math.min(current * pageSize, total)),
          total: format.number(total),
        })
      : undefined;

  const status = t("pagination.status", {
    page: format.number(current),
    pageCount: format.number(safeCount),
  });
  // Through the app's announcer when there is one: a live region that appears with its text is not reliably read.
  // The text itself is then no live region, so nothing is read twice.
  const announce = useAnnounce();
  const announcedPage = useRef(announceOnMount ? undefined : current);
  useEffect(() => {
    if (announcedPage.current === current) return;
    announcedPage.current = current;
    announce?.(range ? `${status} (${range})` : status);
  }, [announce, current, range, status]);

  return (
    <nav
      aria-label={t("pagination.label")}
      className={cn("flex flex-wrap items-center justify-between gap-3 text-sm", className)}
    >
      <p className="text-fg-muted" aria-live={announce ? undefined : "polite"}>
        {status}
        {range ? <span className="ms-2">({range})</span> : null}
      </p>
      {/* Wraps at 320 px in French ("Page précédente" + "Page suivante"), no page-level scroll (round 4). */}
      <div className="flex flex-wrap items-center gap-2">
        <Button
          variant="secondary"
          size="sm"
          // aria-disabled (not disabled) keeps keyboard focus on the button at the first page.
          aria-disabled={current <= 1}
          onClick={() => {
            onPageChange(current - 1);
          }}
          icon={<ChevronLeft aria-hidden="true" className="rtl:-scale-x-100" />}
        >
          {t("pagination.previous")}
        </Button>
        <Button
          variant="secondary"
          size="sm"
          aria-disabled={current >= safeCount}
          onClick={() => {
            onPageChange(current + 1);
          }}
          className="flex-row-reverse"
          icon={<ChevronRight aria-hidden="true" className="rtl:-scale-x-100" />}
        >
          {t("pagination.next")}
        </Button>
      </div>
    </nav>
  );
}
