import { createContext, useContext } from "react";

export type StatusTone = "success" | "info" | "warning" | "danger";

export interface ToastMessage {
  /** Title (translated). */
  readonly title: string;
  readonly description?: string;
  readonly tone?: StatusTone;
  /** Milliseconds before the toast closes (default 6000; paused while hovered or focused). */
  readonly duration?: number;
}

export interface ToastApi {
  /** Shows a notification; announced politely by screen readers (assertively for `danger`). */
  readonly show: (message: ToastMessage) => void;
}

export const ToastContext = createContext<ToastApi | undefined>(undefined);

/** Access to the notifications of the nearest `ToastProvider`. */
export function useToast(): ToastApi {
  const api = useContext(ToastContext);
  if (!api) throw new Error("useToast must be used inside <ToastProvider>.");
  return api;
}
