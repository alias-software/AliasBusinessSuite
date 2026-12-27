import { useLocale, useTranslation } from "@alias/i18n";
import * as ToastPrimitive from "@radix-ui/react-toast";
import { X } from "lucide-react";
import { useCallback, useMemo, useRef, useState, type ReactNode } from "react";
import { cn } from "../cn";
import { toneClasses, toneIcons } from "./tone";
import { ToastContext, type ToastApi, type ToastMessage } from "./toast-context";

interface ToastEntry extends ToastMessage {
  readonly id: number;
}

export interface ToastProviderProps {
  readonly children: ReactNode;
}

/** Hosts the notification region (bottom end corner; F8 moves focus to it). Wrap the app once. */
export function ToastProvider({ children }: ToastProviderProps) {
  const { t } = useTranslation("ui");
  const { direction } = useLocale();
  const [toasts, setToasts] = useState<readonly ToastEntry[]>([]);
  const nextId = useRef(1);

  const show = useCallback((message: ToastMessage) => {
    const id = nextId.current;
    nextId.current += 1;
    setToasts((current) => [...current, { ...message, id }]);
  }, []);
  const api = useMemo<ToastApi>(() => ({ show }), [show]);

  const remove = (id: number) => {
    setToasts((current) => current.filter((toast) => toast.id !== id));
  };

  return (
    <ToastContext.Provider value={api}>
      <ToastPrimitive.Provider
        // Prefix of the screen-reader announcement of each toast.
        label={t("toast.label")}
        duration={6000}
        // Swipe towards the end edge to dismiss: right in French/English, left in Arabic.
        swipeDirection={direction === "rtl" ? "left" : "right"}
      >
        {children}
        {toasts.map((toast) => {
          const tone = toast.tone ?? "info";
          const Icon = toneIcons[tone];
          return (
            <ToastPrimitive.Root
              key={toast.id}
              type={tone === "danger" ? "foreground" : "background"}
              // Errors stay until dismissed (no auto-dismiss, WCAG 2.2.1); others close after `duration`.
              duration={tone === "danger" ? Infinity : (toast.duration ?? 6000)}
              onOpenChange={(open) => {
                if (!open) remove(toast.id);
              }}
              className={cn(
                "pointer-events-auto flex w-full items-start gap-3 rounded-container border p-4 shadow-overlay max-2xs:gap-2 max-2xs:p-2",
                toneClasses[tone],
              )}
            >
              <Icon aria-hidden="true" className="mt-0.5 size-5 shrink-0" />
              <div className="flex min-w-0 flex-1 flex-col gap-1">
                <ToastPrimitive.Title className="text-sm font-semibold wrap-anywhere">
                  <span className="sr-only">{`${t(`toast.tone.${tone}`)} — `}</span>
                  {toast.title}
                </ToastPrimitive.Title>
                {toast.description ? (
                  <ToastPrimitive.Description className="text-sm wrap-anywhere text-fg">
                    {toast.description}
                  </ToastPrimitive.Description>
                ) : null}
              </div>
              <ToastPrimitive.Close
                aria-label={t("toast.close")}
                title={t("toast.close")}
                className="-m-1 inline-flex size-7 shrink-0 items-center justify-center rounded-control hover:bg-surface-sunken"
              >
                <X aria-hidden="true" className="size-4" />
              </ToastPrimitive.Close>
            </ToastPrimitive.Root>
          );
        })}
        {/* The empty viewport lets clicks through, so it never blocks controls in the bottom-end corner. */}
        <ToastPrimitive.Viewport
          // Name of the notification region; Radix substitutes the {hotkey} placeholder (F8).
          label={t("toast.region", { hotkey: "{hotkey}" })}
          className="beside-scrollbar pointer-events-none fixed end-0 bottom-0 z-50 m-0 flex w-full max-w-(--alias-toast-region-width) list-none flex-col gap-2 p-4 max-2xs:p-2"
        />
      </ToastPrimitive.Provider>
    </ToastContext.Provider>
  );
}
