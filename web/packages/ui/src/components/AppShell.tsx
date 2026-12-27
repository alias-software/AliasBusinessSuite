import { useTranslation } from "@alias/i18n";
import { Menu as MenuIcon, type LucideIcon } from "lucide-react";
import {
  useEffect,
  useRef,
  useState,
  type MouseEvent,
  type ReactNode,
  type RefObject,
} from "react";
import { Logo } from "../../brand/Logo";
import { cn } from "../cn";
import { AnnouncerProvider } from "./Announcer";
import { useDensityValue } from "./density-context";
import { Drawer, DrawerContent, DrawerTrigger } from "./Drawer";
import { IconButton } from "./IconButton";
import { mainContentId } from "./main-content";
import { OfflineBanner } from "./OfflineBanner";
import { ZelligeLattice } from "./Zellige";

export interface NavigationItem {
  readonly id: string;
  /** Visible label (translated). */
  readonly label: string;
  readonly href: string;
  readonly icon?: LucideIcon;
  /** The page currently shown (`aria-current="page"`). */
  readonly current?: boolean;
}

export interface AppShellProps {
  /** Main navigation; omitted or empty: no navigation column and no menu button. */
  readonly navigation?: readonly NavigationItem[];
  /** Header controls at the end side: company switcher, language switcher, user menu. */
  readonly headerEnd?: ReactNode;
  /** Link of the wordmark (default "/"). */
  readonly homeHref?: string;
  /** Product name shown after the wordmark, e.g. "CRM" (translated); also part of the home link's name. */
  readonly productName?: string;
  /** Called when a navigation link is activated (client-side routing, T07b); default: normal link. */
  readonly onNavigate?: (item: NavigationItem, event: MouseEvent<HTMLAnchorElement>) => void;
  readonly children: ReactNode;
}

/** Measured height of the sticky header, offline banner included (scroll padding, navigation offset). */
export const headerOffsetProperty = "--alias-shell-header-offset";

/**
 * Publishes the real height of the sticky header on the root element (review N3, WCAG 2.4.11): the offline
 * banner makes it taller than `--alias-shell-header-height`, and focused elements must not be hidden under
 * it. Without a measurement (no layout yet) the CSS default `--alias-shell-header-height` applies.
 */
function usePublishedHeaderHeight(header: RefObject<HTMLElement | null>) {
  useEffect(() => {
    const element = header.current;
    if (!element || typeof ResizeObserver === "undefined") return undefined;
    const root = document.documentElement;
    const publish = () => {
      const { height } = element.getBoundingClientRect();
      if (height > 0) root.style.setProperty(headerOffsetProperty, `${String(height)}px`);
    };
    publish();
    const observer = new ResizeObserver(publish);
    observer.observe(element);
    return () => {
      observer.disconnect();
      root.style.removeProperty(headerOffsetProperty);
    };
  }, [header]);
}

function NavigationList({
  items,
  onActivate,
}: {
  readonly items: readonly NavigationItem[];
  readonly onActivate: (item: NavigationItem, event: MouseEvent<HTMLAnchorElement>) => void;
}) {
  return (
    <ul className="flex flex-col gap-0.5">
      {items.map((item) => {
        const Icon = item.icon;
        return (
          <li key={item.id}>
            <a
              href={item.href}
              aria-current={item.current ? "page" : undefined}
              onClick={(event) => {
                onActivate(item, event);
              }}
              className={cn(
                "group flex min-h-(--alias-shell-nav-item-height) items-center gap-3 rounded-control px-3 text-sm font-medium text-fg",
                "hover:bg-surface-sunken",
                // Current page (Médina): raised sheet, ink navy, bold and a filled diamond — not colour
                // alone (WCAG 1.4.1).
                "aria-[current=page]:bg-surface aria-[current=page]:font-bold aria-[current=page]:text-fg-strong aria-[current=page]:shadow-raised",
              )}
            >
              {Icon ? (
                <Icon
                  aria-hidden="true"
                  className="size-4 shrink-0 text-fg-muted group-aria-[current=page]:text-fg-link"
                />
              ) : (
                <span
                  aria-hidden="true"
                  className="size-2 shrink-0 rotate-45 border border-border-strong group-aria-[current=page]:border-fg-link group-aria-[current=page]:bg-fg-link"
                />
              )}
              <span title={item.label} className="truncate">
                {item.label}
              </span>
            </a>
          </li>
        );
      })}
    </ul>
  );
}

/**
 * Application frame: skip link, header (menu button, wordmark, end-side controls, offline banner inside
 * the banner landmark), main navigation, content and the app's persistent live region (AnnouncerProvider).
 * Desktop (≥ 1024 px): persistent navigation column on the start side; tablet and mobile: the navigation
 * opens in a start-side drawer. Content width is capped for readability.
 *
 * Médina: the header is the ink band (`data-surface="ink"` re-maps the tokens to light-on-navy, so the
 * controls passed in `headerEnd` need no variant) with the zellige lattice at its end edge; the navigation
 * sits on the limestone page. `data-density` (DensityProvider, default "comfortable") selects the row and
 * control tokens.
 */
export function AppShell({
  navigation = [],
  headerEnd,
  homeHref = "/",
  productName,
  onNavigate,
  children,
}: AppShellProps) {
  const { t } = useTranslation("ui");
  const [menuOpen, setMenuOpen] = useState(false);
  const headerRef = useRef<HTMLElement>(null);
  const density = useDensityValue();
  usePublishedHeaderHeight(headerRef);
  const hasNavigation = navigation.length > 0;
  const activate = (item: NavigationItem, event: MouseEvent<HTMLAnchorElement>) => {
    setMenuOpen(false);
    onNavigate?.(item, event);
  };

  return (
    <AnnouncerProvider>
      <div data-density={density} className="min-h-dvh bg-canvas text-fg">
        <a
          href={`#${mainContentId}`}
          className="sr-only rounded-control bg-surface px-4 py-2 text-sm font-semibold text-fg shadow-overlay focus:not-sr-only focus:fixed focus:start-4 focus:top-2 focus:z-50"
        >
          {t("shell.skipToContent")}
        </a>

        <header
          ref={headerRef}
          data-surface="ink"
          className="under-scrollbar sticky top-0 z-30 bg-surface text-fg"
        >
          {/* Never overflow-hidden (QA round 4 H1): the end-side controls keep their size and the brand is
              the only item that shrinks, so nothing interactive is ever clipped at 320 px or in RTL. With large
              text the brand reaches its minimum width and the controls take a second row (T09b, WCAG 1.4.4). The
              lattice is an <svg> sized inside the row (max 60 %), so it needs no clipping either. */}
          <div className="relative flex min-h-(--alias-shell-header-height) flex-wrap content-center items-center gap-2 px-3 py-1 md:px-4">
            <ZelligeLattice className="absolute inset-y-0 end-0 h-full w-(--alias-zellige-band-width) max-w-[60%]" />
            {hasNavigation ? (
              <Drawer open={menuOpen} onOpenChange={setMenuOpen}>
                <DrawerTrigger asChild>
                  <IconButton
                    label={t("shell.openNavigation")}
                    icon={<MenuIcon />}
                    className="h-(--alias-shell-header-control-size) w-(--alias-shell-header-control-size) lg:hidden"
                  />
                </DrawerTrigger>
                {/* Dialog named "Menu"; the navigation landmark inside keeps its own name. */}
                <DrawerContent side="start" title={t("shell.menu")}>
                  <nav aria-label={t("shell.navigation")}>
                    <NavigationList items={navigation} onActivate={activate} />
                  </nav>
                </DrawerContent>
              </Drawer>
            ) : null}
            <div className="flex min-w-(--alias-shell-brand-min-width) flex-1">
              <a
                href={homeHref}
                aria-label={
                  productName ? t("brand.homeProduct", { product: productName }) : t("brand.home")
                }
                className="relative inline-flex h-(--alias-shell-header-control-size) min-w-0 items-center gap-2.5 overflow-x-clip rounded-control px-2"
              >
                {/* Below 640 px: the mark and the product name ("CRM"), so the header controls fit at 320 px
                  (QA round 4 H1); the link's name stays "ALIAS CRM — accueil", which contains the visible
                  text (WCAG 2.5.3). Without a product name the wordmark stays at every width. */}
                <Logo {...(productName ? { wordmarkClassName: "hidden sm:inline" } : {})} />
                {/* The space keeps the visible text "ALIAS CRM" a prefix of the label (WCAG 2.5.3, review F1). */}
                {productName ? (
                  <>
                    {" "}
                    <span className="truncate text-base font-medium text-fg-muted">
                      {productName}
                    </span>
                  </>
                ) : null}
              </a>
            </div>
            <div className="relative ms-auto flex shrink-0 items-center gap-1 sm:gap-1.5">
              {headerEnd}
            </div>
          </div>
          <OfflineBanner />
        </header>

        <div className="flex">
          {hasNavigation ? (
            <nav
              aria-label={t("shell.navigation")}
              className="sticky top-(--alias-shell-header-offset) hidden h-[calc(100dvh_-_var(--alias-shell-header-offset))] w-(--alias-shell-nav-width) shrink-0 overflow-y-auto border-e border-border bg-canvas px-3 py-5 lg:block"
            >
              <NavigationList items={navigation} onActivate={activate} />
            </nav>
          ) : null}
          {/* tabIndex -1: target of the skip link; no focus ring on the whole region (focus is programmatic). */}
          <main id={mainContentId} tabIndex={-1} className="min-w-0 flex-1 outline-none">
            <div className="mx-auto w-full max-w-(--alias-shell-content-max-width) px-4 py-(--alias-shell-content-padding-block) md:px-6 lg:px-7">
              {children}
            </div>
          </main>
        </div>
      </div>
    </AnnouncerProvider>
  );
}
