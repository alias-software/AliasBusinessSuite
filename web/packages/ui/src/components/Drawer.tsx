import { useTranslation } from "@alias/i18n";
import * as DialogPrimitive from "@radix-ui/react-dialog";
import { X } from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "../cn";
import { overlayClassName } from "./Dialog";
import { IconButton } from "./IconButton";

export const Drawer = DialogPrimitive.Root;
export const DrawerTrigger = DialogPrimitive.Trigger;
export const DrawerClose = DialogPrimitive.Close;

/** Logical side: `end` is the right edge in French/English and the left edge in Arabic. */
export type DrawerSide = "start" | "end";

export interface DrawerContentProps {
  readonly title: string;
  readonly description?: string;
  readonly side?: DrawerSide;
  readonly footer?: ReactNode;
  readonly className?: string;
  readonly children?: ReactNode;
}

const sideClasses: Record<DrawerSide, string> = {
  end: "end-0 border-s",
  start: "start-0 border-e",
};

/**
 * Side sheet (modal, Radix Dialog): forms and details next to a list. Anchored to a logical side, so it
 * opens from the right in French/English and from the left in Arabic. Full width on mobile.
 */
export function DrawerContent({
  title,
  description,
  side = "end",
  footer,
  className,
  children,
}: DrawerContentProps) {
  const { t } = useTranslation("ui");
  return (
    <DialogPrimitive.Portal>
      <DialogPrimitive.Overlay className={overlayClassName} />
      <DialogPrimitive.Content
        data-side={side}
        className={cn(
          "fixed inset-y-0 z-50 flex w-full max-w-(--alias-drawer-width) flex-col border-border bg-surface text-fg shadow-overlay",
          sideClasses[side],
          className,
        )}
        {...(description ? {} : { "aria-describedby": undefined })}
      >
        <div className="flex items-start justify-between gap-4 border-b border-border px-6 py-4">
          <div className="flex flex-col gap-1">
            <DialogPrimitive.Title className="text-lg font-semibold text-fg">
              {title}
            </DialogPrimitive.Title>
            {description ? (
              <DialogPrimitive.Description className="text-sm text-fg-muted">
                {description}
              </DialogPrimitive.Description>
            ) : null}
          </div>
          <DialogPrimitive.Close asChild>
            <IconButton label={t("drawer.close")} icon={<X />} size="sm" className="-me-2" />
          </DialogPrimitive.Close>
        </div>
        <div className="flex-1 overflow-y-auto px-6 py-4">{children}</div>
        {footer ? (
          <div className="flex flex-wrap justify-end gap-2 border-t border-border px-6 py-4">
            {footer}
          </div>
        ) : null}
      </DialogPrimitive.Content>
    </DialogPrimitive.Portal>
  );
}
