import { useTranslation } from "@alias/i18n";
import * as DialogPrimitive from "@radix-ui/react-dialog";
import { X } from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "../cn";
import { IconButton } from "./IconButton";

export const Dialog = DialogPrimitive.Root;
export const DialogTrigger = DialogPrimitive.Trigger;
export const DialogClose = DialogPrimitive.Close;

export const overlayClassName = "fixed inset-0 z-40 bg-overlay";

export interface DialogContentProps {
  /** Title (translated); names the dialog for assistive technology. */
  readonly title: string;
  /** Short description under the title; linked as the accessible description. */
  readonly description?: string;
  /** Actions row at the bottom (end-aligned, e.g. Cancel + Confirm). */
  readonly footer?: ReactNode;
  readonly className?: string;
  readonly children?: ReactNode;
}

/**
 * Modal dialog (Radix): focus is trapped inside and restored to the trigger on close, Escape closes,
 * the page behind is inert. The close button label is translated.
 */
export function DialogContent({
  title,
  description,
  footer,
  className,
  children,
}: DialogContentProps) {
  const { t } = useTranslation("ui");
  return (
    <DialogPrimitive.Portal>
      <DialogPrimitive.Overlay className={overlayClassName} />
      <DialogPrimitive.Content
        className={cn(
          // Centred with inset + auto margins: no translate, so it is direction-independent.
          "fixed inset-0 z-50 m-auto flex h-fit max-h-[calc(100dvh_-_var(--alias-overlay-viewport-gap))] w-[min(calc(100vw_-_var(--alias-overlay-viewport-gap)),var(--alias-dialog-width))] flex-col",
          "rounded-overlay border border-border bg-surface text-fg shadow-overlay",
          className,
        )}
        {...(description ? {} : { "aria-describedby": undefined })}
      >
        <div className="flex items-start justify-between gap-4 px-6 pt-5 pb-2">
          <div className="flex flex-col gap-1">
            <DialogPrimitive.Title className="text-lg font-bold tracking-tight text-fg-strong">
              {title}
            </DialogPrimitive.Title>
            {description ? (
              <DialogPrimitive.Description className="text-sm text-fg-muted">
                {description}
              </DialogPrimitive.Description>
            ) : null}
          </div>
          <DialogPrimitive.Close asChild>
            <IconButton label={t("dialog.close")} icon={<X />} size="sm" className="-me-2" />
          </DialogPrimitive.Close>
        </div>
        {children ? <div className="overflow-y-auto px-6 py-3">{children}</div> : null}
        {footer ? (
          <div className="flex flex-wrap justify-end gap-2 border-t border-border px-6 py-4">
            {footer}
          </div>
        ) : null}
      </DialogPrimitive.Content>
    </DialogPrimitive.Portal>
  );
}
