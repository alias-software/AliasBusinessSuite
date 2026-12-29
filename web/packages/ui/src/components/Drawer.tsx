import { useTranslation } from "@alias/i18n";
import * as DialogPrimitive from "@radix-ui/react-dialog";
import { X } from "lucide-react";
import { useRef, type ReactNode, type RefObject } from "react";
import { cn } from "../cn";
import { overlayClassName } from "./Dialog";
import { IconButton } from "./IconButton";
import { focusMainContent } from "./main-content";
import { ZelligeStrip } from "./Zellige";

export const Drawer = DialogPrimitive.Root;
export const DrawerTrigger = DialogPrimitive.Trigger;
export const DrawerClose = DialogPrimitive.Close;

/** Logical side: `end` is the right edge in French/English and the left edge in Arabic. */
export type DrawerSide = "start" | "end";

export interface DrawerContentProps {
  /** Names the sheet. For user data (a record's name), pass it in `<bdi>`: it keeps its own direction. */
  readonly title: ReactNode;
  readonly description?: string;
  /** Shown before the title, e.g. a record's monogram (decorative: the title names the record). */
  readonly media?: ReactNode;
  readonly side?: DrawerSide;
  readonly footer?: ReactNode;
  readonly className?: string;
  readonly children?: ReactNode;
  /**
   * Element to focus when the sheet opens (e.g. a form's first field); default: the first focusable element.
   * Use this instead of `autoFocus` inside the sheet: an element that is already focused when the sheet mounts
   * stops Radix from announcing the open, so the opener is not recorded and focus falls to the page body on
   * close (review F-R2-1).
   */
  readonly initialFocusRef?: RefObject<HTMLElement | null>;
}

// Mobile: full-height sheet on the edge. From the tablet width up (Médina): a floating sheet inset from the
// edge, with rounded corners.
const sideClasses: Record<DrawerSide, string> = {
  end: "end-0 border-s md:end-(--alias-drawer-inset)",
  start: "start-0 border-e md:start-(--alias-drawer-inset)",
};

/**
 * Side sheet (modal, Radix Dialog): forms and details next to a list. Anchored to a logical side, so it
 * opens from the right in French/English and from the left in Arabic. Full width on mobile. A zellige strip
 * marks its top edge (Médina). When it closes, focus returns to the element that had it when the sheet
 * opened (a list link that changed the route, not only a `DrawerTrigger`), so keyboard users keep their place. If that
 * element is gone, hidden or disabled, focus goes to the page's content.
 */
export function DrawerContent({
  title,
  description,
  media,
  side = "end",
  footer,
  className,
  children,
  initialFocusRef,
}: DrawerContentProps) {
  const { t } = useTranslation("ui");
  // Recorded when the sheet opens, not when this component mounts: a sheet that stays mounted while closed
  // (the AppShell mobile menu) would otherwise return focus to whatever was focused at mount (review L1).
  const opener = useRef<Element | null>(null);
  const openFocus = (event: Event) => {
    opener.current = document.activeElement;
    const initial = initialFocusRef?.current;
    if (initial) {
      event.preventDefault();
      initial.focus();
    }
  };
  const returnFocus = (event: Event) => {
    const element = opener.current;
    opener.current = null;
    if (element instanceof HTMLElement && element !== document.body && element.isConnected) {
      event.preventDefault();
      element.focus();
      if (document.activeElement === element) return;
      // Still there but hidden (the menu button after a tablet is turned) or disabled: it did not take the focus,
      // which would fall to the page body (T09d R3-1).
    }
    // Also when the opener is gone (a row or a button of a list loaded again), or the sheet was opened by its address.
    if (focusMainContent()) event.preventDefault();
  };
  return (
    <DialogPrimitive.Portal>
      <DialogPrimitive.Overlay className={overlayClassName} />
      <DialogPrimitive.Content
        data-side={side}
        className={cn(
          "fixed inset-y-0 z-50 flex w-full max-w-(--alias-drawer-width) flex-col overflow-x-hidden overflow-y-auto border-border bg-surface text-fg shadow-overlay",
          "md:inset-y-(--alias-drawer-inset) md:rounded-overlay md:border",
          sideClasses[side],
          className,
        )}
        {...(description ? {} : { "aria-describedby": undefined })}
        onOpenAutoFocus={openFocus}
        onCloseAutoFocus={returnFocus}
      >
        <ZelligeStrip />
        <div className="flex items-start justify-between gap-4 border-b border-border px-6 pt-5 pb-4 max-2xs:px-3">
          {media ? (
            <div data-drawer-media="" aria-hidden="true" className="shrink-0 max-2xs:hidden">
              {media}
            </div>
          ) : null}
          <div className="flex min-w-0 flex-1 flex-col gap-1">
            <DialogPrimitive.Title className="text-xl font-bold tracking-tight wrap-anywhere text-fg-strong">
              {title}
            </DialogPrimitive.Title>
            {description ? (
              <DialogPrimitive.Description className="text-sm wrap-anywhere text-fg-muted">
                {description}
              </DialogPrimitive.Description>
            ) : null}
          </div>
          <DialogPrimitive.Close asChild>
            <IconButton label={t("drawer.close")} icon={<X />} size="sm" className="-me-2" />
          </DialogPrimitive.Close>
        </div>
        <div className="min-h-(--alias-drawer-body-min-height) flex-1 overflow-y-auto px-6 py-4 max-2xs:px-3">
          {children}
        </div>
        {footer ? (
          <div className="flex flex-wrap justify-end gap-2.5 border-t border-border px-6 py-3.5 max-2xs:px-3">
            {footer}
          </div>
        ) : null}
      </DialogPrimitive.Content>
    </DialogPrimitive.Portal>
  );
}
