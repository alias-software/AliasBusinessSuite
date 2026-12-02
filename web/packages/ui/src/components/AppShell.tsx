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
import { Drawer, DrawerContent, DrawerTrigger } from "./Drawer";
import { IconButton } from "./IconButton";
import { OfflineBanner } from "./OfflineBanner";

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
  /** Called when a navigation link is activated (client-side routing, T07b); default: normal link. */
  readonly onNavigate?: (item: NavigationItem, event: MouseEvent<HTMLAnchorElement>) => void;
  readonly children: ReactNode;
}

export const mainContentId = "alias-main";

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
                "flex min-h-10 items-center gap-3 rounded-control border-s-4 border-transparent px-3 text-sm font-medium text-fg-muted",
                "hover:bg-surface-sunken hover:text-fg",
                // Current page: colour, weight and the start bar (not colour alone, WCAG 1.4.1).
                "aria-[current=page]:border-action aria-[current=page]:bg-selected aria-[current=page]:font-semibold aria-[current=page]:text-on-selected",
              )}
            >
              {Icon ? <Icon aria-hidden="true" className="size-4 shrink-0" /> : null}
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
 * the banner landmark), main navigation, content and the app's persistent live region (AnnouncerProvider). Desktop (≥ 1024 px): persistent navigation column on the start side; tablet and
 * mobile: the navigation opens in a start-side drawer. Content width is capped for readability.
 */
export function AppShell({
  navigation = [],
  headerEnd,
  homeHref = "/",
  onNavigate,
  children,
}: AppShellProps) {
  const { t } = useTranslation("ui");
  const [menuOpen, setMenuOpen] = useState(false);
  const headerRef = useRef<HTMLElement>(null);
  usePublishedHeaderHeight(headerRef);
  const hasNavigation = navigation.length > 0;
  const activate = (item: NavigationItem, event: MouseEvent<HTMLAnchorElement>) => {
    setMenuOpen(false);
    onNavigate?.(item, event);
  };

  return (
    <AnnouncerProvider>
      <div className="min-h-dvh bg-canvas text-fg">
        <a
          href={`#${mainContentId}`}
          className="sr-only rounded-control bg-surface px-4 py-2 text-sm font-semibold text-fg shadow-overlay focus:not-sr-only focus:fixed focus:start-4 focus:top-2 focus:z-50"
        >
          {t("shell.skipToContent")}
        </a>

        <header ref={headerRef} className="sticky top-0 z-30 border-b border-border bg-surface">
          <div className="flex h-(--alias-shell-header-height) items-center gap-2 px-3 md:px-4">
            {hasNavigation ? (
              <Drawer open={menuOpen} onOpenChange={setMenuOpen}>
                <DrawerTrigger asChild>
                  <IconButton
                    label={t("shell.openNavigation")}
                    icon={<MenuIcon />}
                    className="lg:hidden"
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
            <a
              href={homeHref}
              aria-label={t("brand.home")}
              className="inline-flex h-(--alias-control-height-md) items-center rounded-control px-2"
            >
              <Logo />
            </a>
            <div className="ms-auto flex min-w-0 items-center gap-1 sm:gap-2">{headerEnd}</div>
          </div>
          <OfflineBanner />
        </header>

        <div className="flex">
          {hasNavigation ? (
            <nav
              aria-label={t("shell.navigation")}
              className="sticky top-(--alias-shell-header-offset) hidden h-[calc(100dvh_-_var(--alias-shell-header-offset))] w-(--alias-shell-nav-width) shrink-0 overflow-y-auto border-e border-border bg-surface p-3 lg:block"
            >
              <NavigationList items={navigation} onActivate={activate} />
            </nav>
          ) : null}
          {/* tabIndex -1: target of the skip link; no focus ring on the whole region (focus is programmatic). */}
          <main id={mainContentId} tabIndex={-1} className="min-w-0 flex-1 outline-none">
            <div className="mx-auto w-full max-w-(--alias-shell-content-max-width) px-4 py-6 md:px-6 lg:px-8">
              {children}
            </div>
          </main>
        </div>
      </div>
    </AnnouncerProvider>
  );
}
