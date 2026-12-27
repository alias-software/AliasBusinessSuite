import { useTranslation } from "@alias/i18n";
import { WifiOff } from "lucide-react";
import { cn } from "../cn";
import { useOnlineStatus } from "./useOnlineStatus";

export interface OfflineBannerProps {
  readonly className?: string;
}

/**
 * Banner shown while the browser is offline. The live region is always rendered so the change is
 * announced by screen readers when the connection drops.
 */
export function OfflineBanner({ className }: OfflineBannerProps) {
  const { t } = useTranslation("ui");
  const online = useOnlineStatus();
  return (
    <div role="status" aria-live="polite">
      {online ? null : (
        <div
          className={cn(
            "under-scrollbar flex items-start gap-3 border-b border-warning-border bg-warning-bg px-4 py-3 text-sm text-warning-fg [--alias-band-color:var(--alias-color-warning-bg)]",
            className,
          )}
        >
          <WifiOff aria-hidden="true" className="mt-0.5 size-4 shrink-0" />
          <p>
            <strong className="font-semibold">{t("offline.title")}</strong>{" "}
            {t("offline.description")}
          </p>
        </div>
      )}
    </div>
  );
}
