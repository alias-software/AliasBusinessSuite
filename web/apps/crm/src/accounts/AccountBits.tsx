import type { AccountSource } from "@alias/api-client";
import { useTranslation } from "@alias/i18n";
import { Badge } from "@alias/ui";
import { PenLine, RefreshCw } from "lucide-react";

/** Where the account comes from: typed in ALIAS, or synchronised from the ERP (icon + text). */
export function SourceBadge({ source }: { readonly source: AccountSource }) {
  const { t } = useTranslation("crm");
  return source === "erp" ? (
    <Badge tone="info" icon={RefreshCw}>
      {t("accounts.source.erp")}
    </Badge>
  ) : (
    <Badge tone="neutral" icon={PenLine}>
      {t("accounts.source.manual")}
    </Badge>
  );
}

/** A missing optional value: a dash on screen, "Not provided" for screen readers. */
export function EmptyValue() {
  const { t } = useTranslation("crm");
  return (
    <span className="text-fg-muted">
      <span aria-hidden="true">—</span>
      <span className="sr-only">{t("accounts.none")}</span>
    </span>
  );
}

/** Identifiers (ICE, code): Latin digits kept left-to-right inside Arabic text, tabular figures. */
export function Identifier({ value }: { readonly value: string | null }) {
  return value === null ? (
    <EmptyValue />
  ) : (
    <bdi dir="ltr" className="tabular-nums">
      {value}
    </bdi>
  );
}

/**
 * An account name on one line, cut at its own end when it is too long (an Arabic name on its left side, even in
 * French), with the full name in the tooltip. It sits at the start edge of the page, like the other names.
 */
export function AccountName({ name }: { readonly name: string }) {
  return (
    <bdi title={name} className="block truncate">
      {name}
    </bdi>
  );
}
