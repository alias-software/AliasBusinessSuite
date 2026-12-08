import { useTranslation } from "@alias/i18n";
import { createColumnHelper, tableFeatures, useTable, type RowData } from "@tanstack/react-table";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { cn } from "../cn";
import { announceDelayMs, useAnnounce } from "./announcer-context";
import { EmptyState } from "./EmptyState";
import { Skeleton } from "./Skeleton";

export interface DataTableColumn<TRow extends RowData> {
  readonly id: string;
  /** Column header (translated); also the field label in the mobile cards. */
  readonly header: string;
  readonly cell: (row: TRow) => ReactNode;
  /** Numbers and amounts align to the end (right in LTR, left in RTL). */
  readonly align?: "start" | "end";
  /** The column used as the title of each mobile card (default: the first column). */
  readonly primary?: boolean;
  /**
   * Hide the column in the table below this width (lg 1024, xl 1280, wide 1440, 2xl 1536 px) so the table
   * fits without scrolling; the value stays in the mobile cards. Show it elsewhere (record, search).
   */
  readonly hideBelow?: "lg" | "xl" | "wide" | "2xl";
}

const hideBelowClasses = {
  lg: "hidden lg:table-cell",
  xl: "hidden xl:table-cell",
  wide: "hidden wide:table-cell",
  "2xl": "hidden 2xl:table-cell",
} as const;

export interface DataTableProps<TRow extends RowData> {
  readonly columns: readonly DataTableColumn<TRow>[];
  readonly data: readonly TRow[];
  readonly getRowId: (row: TRow) => string;
  /** Accessible name of the table (translated). Visually hidden unless `showCaption`. */
  readonly caption: string;
  readonly showCaption?: boolean;
  /**
   * Shows skeleton rows and announces the loading state: through the app's AnnouncerProvider when there is
   * one, otherwise through the table's own persistent status region.
   */
  readonly loading?: boolean;
  /** Rendered instead of the table when `data` is empty (default: a generic EmptyState). */
  readonly empty?: ReactNode;
  /**
   * Content of a mobile card (below 768 px) for one row, when the default (primary column as the title, the
   * other columns as label/value pairs) does not fit the data, e.g. a status chip and an amount on one line.
   */
  readonly renderCard?: (row: TRow) => ReactNode;
  readonly className?: string;
}

// Core features only (no client-side sorting/filtering: the API pages, sorts and filters).
const features = tableFeatures({});
const skeletonRows = 5;

interface HorizontalOverflow {
  /** Wider than its box (horizontal scrolling). */
  readonly overflowing: boolean;
  /** Content remains beyond the end edge (right in LTR, left in RTL, where `scrollLeft` is negative). */
  readonly hiddenEnd: boolean;
  /** Height of the bottom border plus a classic horizontal scrollbar (px); the fade stays off the track. */
  readonly bottomInset: number;
}

/**
 * Horizontal overflow of a scroller, re-measured when the element or its first child (the table) resizes
 * and on scroll (returned callback). Overflow is assumed when it cannot be measured (no ResizeObserver).
 */
function useHorizontalOverflow(
  element: HTMLElement | null,
): readonly [HorizontalOverflow, () => void] {
  const [state, setState] = useState<HorizontalOverflow>(() => ({
    overflowing: typeof ResizeObserver === "undefined",
    hiddenEnd: false,
    bottomInset: 1,
  }));
  const measure = useCallback(() => {
    if (!element) return;
    const overflowing = element.scrollWidth > element.clientWidth;
    const remaining = element.scrollWidth - element.clientWidth - Math.abs(element.scrollLeft);
    const hiddenEnd = overflowing && remaining > 1;
    // offsetHeight - clientHeight = both borders + the scrollbar track (0 with overlay scrollbars).
    const bottomInset = Math.max(1, element.offsetHeight - element.clientHeight - 1);
    setState((previous) =>
      previous.overflowing === overflowing &&
      previous.hiddenEnd === hiddenEnd &&
      previous.bottomInset === bottomInset
        ? previous
        : { overflowing, hiddenEnd, bottomInset },
    );
  }, [element]);
  useEffect(() => {
    if (!element || typeof ResizeObserver === "undefined") return undefined;
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    if (element.firstElementChild) observer.observe(element.firstElementChild);
    return () => {
      observer.disconnect();
    };
  }, [element, measure]);
  return [state, measure] as const;
}

/**
 * Data table (TanStack Table, headless): a semantic `<table>` from the tablet width (768 px) up, and a
 * list of cards on mobile, so the desktop grid is never forced onto a phone. Sorting, filtering and paging
 * happen on the server (pair with `Pagination`). Error and permission states are rendered by the page.
 */
export function DataTable<TRow extends RowData>({
  columns,
  data,
  getRowId,
  caption,
  showCaption = false,
  loading = false,
  empty,
  renderCard,
  className,
}: DataTableProps<TRow>) {
  const { t } = useTranslation("ui");
  const tableColumns = useMemo(() => {
    const helper = createColumnHelper<typeof features, TRow>();
    return helper.columns(
      columns.map((column) =>
        helper.display({
          id: column.id,
          header: column.header,
          cell: (context) => column.cell(context.row.original),
        }),
      ),
    );
  }, [columns]);
  const table = useTable({
    features,
    columns: tableColumns,
    data,
    getRowId: (row) => getRowId(row),
  });
  const byId = useMemo(() => new Map(columns.map((column) => [column.id, column])), [columns]);
  const primaryId = (columns.find((column) => column.primary) ?? columns[0])?.id;

  const alignClass = (id: string) => {
    const column = byId.get(id);
    return cn(
      column?.align === "end" ? "text-end" : "text-start",
      column?.hideBelow ? hideBelowClasses[column.hideBelow] : undefined,
    );
  };
  const isEmpty = !loading && data.length === 0;

  // Loading announcement (review N2): the text is never rendered together with the region, which a screen
  // reader would not announce on the first load. With an app announcer, its long-lived region is used;
  // otherwise the local region mounts empty and receives the text after a delay (a passive effect may run
  // before the first paint after a discrete event, review round 3 L-1).
  const [scroller, setScroller] = useState<HTMLDivElement | null>(null);
  // Review N6/R2-4: the scroller is a named, focusable region only when it scrolls (keyboard users can
  // then scroll it); otherwise it is not an extra tab stop.
  // Review F1: a fade on the end edge shows that more columns follow (decorative; the region is named and
  // focusable for keyboard scrolling).
  const [{ overflowing: scrollable, hiddenEnd, bottomInset }, updateOverflow] =
    useHorizontalOverflow(scroller);
  const announce = useAnnounce();
  const statusRef = useRef<HTMLParagraphElement>(null);
  const loadingText = t("table.loading");
  useEffect(() => {
    if (!loading) return undefined;
    if (announce) return announce(loadingText);
    const status = statusRef.current;
    if (!status) return undefined;
    const timer = setTimeout(() => {
      status.textContent = loadingText;
    }, announceDelayMs);
    return () => {
      clearTimeout(timer);
      status.textContent = "";
    };
  }, [announce, loading, loadingText]);

  return (
    <div className={className}>
      {/* Persistent live region (outside the busy area), only without an app announcer; text set above. */}
      {announce ? null : <p ref={statusRef} role="status" className="sr-only" />}
      {isEmpty ? (empty ?? <EmptyState />) : null}
      {isEmpty ? null : (
        <div aria-busy={loading || undefined}>
          {/* Tablet and desktop: semantic table; when it overflows, the scroller is focusable so keyboard users can scroll it. */}
          <div className="relative hidden md:block">
            <div
              ref={setScroller}
              {...(scrollable ? { role: "region", "aria-label": caption, tabIndex: 0 } : {})}
              onScroll={updateOverflow}
              className="relative overflow-x-auto rounded-container border border-border bg-surface"
            >
              {/* Médina sheet: sand header row, ink-navy headings, warm hairlines between rows. */}
              <table className="w-full border-collapse text-sm">
                <caption
                  className={showCaption ? "px-4 py-3 text-start font-semibold text-fg" : "sr-only"}
                >
                  {caption}
                </caption>
                <thead className="bg-(--alias-table-header-bg)">
                  {table.getHeaderGroups().map((group) => (
                    <tr key={group.id}>
                      {group.headers.map((header) => (
                        <th
                          key={header.id}
                          scope="col"
                          className={cn(
                            "h-(--alias-table-header-height) border-b border-border px-(--alias-table-cell-padding-x) text-(length:--alias-table-header-font) font-semibold whitespace-nowrap text-fg-strong",
                            alignClass(header.column.id),
                          )}
                        >
                          {header.isPlaceholder ? null : <table.FlexRender header={header} />}
                        </th>
                      ))}
                    </tr>
                  ))}
                </thead>
                <tbody>
                  {loading
                    ? Array.from({ length: skeletonRows }, (_, index) => (
                        <tr
                          key={`skeleton-${String(index)}`}
                          aria-hidden="true"
                          className="[&:last-child>td]:border-b-0"
                        >
                          {columns.map((column) => (
                            <td
                              key={column.id}
                              className={cn(
                                "h-(--alias-table-row-height) border-b border-border-subtle px-(--alias-table-cell-padding-x)",
                                alignClass(column.id),
                              )}
                            >
                              <Skeleton className="h-4 w-full" />
                            </td>
                          ))}
                        </tr>
                      ))
                    : table.getRowModel().rows.map((row) => (
                        <tr
                          key={row.id}
                          className="hover:bg-surface-hover [&:last-child>td]:border-b-0"
                        >
                          {row.getAllCells().map((cell) => (
                            <td
                              key={cell.id}
                              className={cn(
                                "h-(--alias-table-row-height) border-b border-border-subtle px-(--alias-table-cell-padding-x) text-fg",
                                alignClass(cell.column.id),
                              )}
                            >
                              <table.FlexRender cell={cell} />
                            </td>
                          ))}
                        </tr>
                      ))}
                </tbody>
              </table>
            </div>
            {hiddenEnd ? (
              <div
                aria-hidden="true"
                data-alias-scroll-fade=""
                style={{ insetBlockEnd: `${String(bottomInset)}px` }}
                className={cn(
                  "pointer-events-none absolute inset-bs-px end-px w-12 from-surface to-transparent ltr:bg-linear-to-l rtl:bg-linear-to-r",
                  // Above a classic scrollbar track only the top corner meets the sheet's rounded edge.
                  bottomInset > 1 ? "rounded-se-container" : "rounded-e-container",
                )}
              />
            ) : null}
          </div>

          {/* Mobile: one card per row, header labels repeated as field names */}
          <ul aria-label={caption} className="flex flex-col gap-2.5 md:hidden">
            {loading
              ? Array.from({ length: 3 }, (_, index) => (
                  <li
                    key={`skeleton-${String(index)}`}
                    aria-hidden="true"
                    className="flex flex-col gap-2 rounded-container border border-border bg-surface p-(--alias-card-padding)"
                  >
                    <Skeleton className="h-5 w-1/2" />
                    <Skeleton className="h-4 w-full" />
                    <Skeleton className="h-4 w-2/3" />
                  </li>
                ))
              : table.getRowModel().rows.map((row) => {
                  const cardClassName =
                    "flex flex-col gap-(--alias-card-gap) rounded-container border border-border bg-surface p-(--alias-card-padding)";
                  if (renderCard) {
                    return (
                      <li key={row.id} className={cardClassName}>
                        {renderCard(row.original)}
                      </li>
                    );
                  }
                  const cells = row.getAllCells();
                  const primary = cells.find((cell) => cell.column.id === primaryId);
                  return (
                    <li key={row.id} className={cardClassName}>
                      {primary ? (
                        <div className="text-base font-semibold text-fg-strong">
                          <table.FlexRender cell={primary} />
                        </div>
                      ) : null}
                      <dl className="grid grid-cols-[minmax(0,2fr)_minmax(0,3fr)] gap-x-3 gap-y-1.5 text-sm">
                        {cells
                          .filter((cell) => cell.column.id !== primaryId)
                          .map((cell) => (
                            <div key={cell.id} className="contents">
                              <dt className="text-fg-muted">{byId.get(cell.column.id)?.header}</dt>
                              <dd className="min-w-0 text-fg">
                                <table.FlexRender cell={cell} />
                              </dd>
                            </div>
                          ))}
                      </dl>
                    </li>
                  );
                })}
          </ul>
        </div>
      )}
    </div>
  );
}
