import { isValidEmail, type Account } from "@alias/api-client";
import { isolateText, useFormatters, useTranslation } from "@alias/i18n";
import {
  Drawer,
  DrawerContent,
  EmptyState,
  ErrorState,
  LoadingState,
  Monogram,
  PermissionDenied,
} from "@alias/ui";
import { SearchX } from "lucide-react";
import type { ReactNode } from "react";
import { useResource } from "../data/useResource";
import { useErrorDescription } from "../problems";
import { useSession } from "../session/session-context";
import { EmptyValue, Identifier, SourceBadge } from "./AccountBits";
import { useCountryName } from "./country";

/** Only §3-valid addresses without URL delimiters become `mailto:` links (no injected query or headers). */
function isMailtoSafe(email: string): boolean {
  return isValidEmail(email) && !/[?#%&/\\:]/.test(email);
}

function Item({ label, children }: { readonly label: string; readonly children: ReactNode }) {
  return (
    <div className="flex min-w-0 flex-col gap-0.5 rounded-control bg-surface-hover px-3 py-2.5">
      <dt className="text-xs text-fg-muted">{label}</dt>
      <dd className="min-w-0 text-sm font-semibold wrap-anywhere text-fg">{children}</dd>
    </div>
  );
}

function AccountFacts({ account }: { readonly account: Account }) {
  const { t } = useTranslation("crm");
  const format = useFormatters();
  const country = useCountryName();
  return (
    <div className="flex flex-col gap-5">
      <div className="flex">
        <SourceBadge source={account.source} />
      </div>
      <dl className="grid grid-cols-1 gap-2 sm:grid-cols-2">
        <Item label={t("accounts.fields.code")}>
          <Identifier value={account.code} />
        </Item>
        <Item label={t("accounts.fields.ice")}>
          <Identifier value={account.ice} />
        </Item>
        <Item label={t("accounts.fields.email")}>
          {account.email === null ? (
            <EmptyValue />
          ) : !isMailtoSafe(account.email) ? (
            // Not a §3 address (e.g. older ERP data): shown as text, never turned into a link (T08-S3).
            <bdi dir="ltr">{account.email}</bdi>
          ) : (
            // Fixed scheme: the address is data, never a URL from the API (review S5).
            <a
              href={`mailto:${account.email}`}
              dir="ltr"
              className="text-fg-link underline-offset-2 hover:text-fg-link-hover hover:underline"
            >
              {account.email}
            </a>
          )}
        </Item>
        <Item label={t("accounts.fields.phone")}>
          {account.phone === null ? (
            <EmptyValue />
          ) : (
            <a
              href={`tel:${account.phone.replace(/[^\d+]/g, "")}`}
              dir="ltr"
              className="text-fg-link underline-offset-2 hover:text-fg-link-hover hover:underline"
            >
              {account.phone}
            </a>
          )}
        </Item>
        <Item label={t("accounts.fields.city")}>
          {account.city === null ? <EmptyValue /> : <bdi>{account.city}</bdi>}
        </Item>
        <Item label={t("accounts.fields.country")}>{country(account.countryCode)}</Item>
      </dl>
      <dl className="grid grid-cols-1 gap-x-4 gap-y-1 border-t border-border pt-4 text-sm sm:grid-cols-2">
        <div className="flex flex-col">
          <dt className="text-xs text-fg-muted">{t("accounts.detail.created")}</dt>
          <dd>{format.dateTime(account.createdAt)}</dd>
        </div>
        <div className="flex flex-col">
          <dt className="text-xs text-fg-muted">{t("accounts.detail.updated")}</dt>
          <dd>{format.dateTime(account.updatedAt)}</dd>
        </div>
      </dl>
    </div>
  );
}

export interface AccountDetailDrawerProps {
  readonly id: string;
  readonly onClose: () => void;
}

/**
 * Account record ("dossier", Médina mockup): arch monogram, name, source and the §3 fields. An id of
 * another company answers 404 (AT-M1-06) and is shown exactly like an unknown id.
 */
export function AccountDetailDrawer({ id, onClose }: AccountDetailDrawerProps) {
  const { t } = useTranslation("crm");
  const errorDescription = useErrorDescription();
  const { api } = useSession();
  const country = useCountryName();
  const { state, reload } = useResource(`account:${id}`, (signal) =>
    api.getAccount(id, { signal }),
  );

  let title: ReactNode = t("accounts.detail.loadingTitle");
  let description: string | undefined;
  let media: ReactNode;
  let body: ReactNode = <LoadingState lines={6} label={t("accounts.detail.loading")} />;
  if (state.status === "success") {
    const account = state.data;
    title = <bdi>{account.name}</bdi>;
    description = account.city
      ? t("accounts.detail.place", {
          city: isolateText(account.city),
          country: country(account.countryCode),
        })
      : country(account.countryCode);
    media = <Monogram name={account.name} size="lg" tone="ink" />;
    body = <AccountFacts account={account} />;
  } else if (state.status === "error") {
    const { error } = state;
    if (error.kind === "not-found") {
      title = t("accounts.detail.notFoundTitle");
      body = (
        <EmptyState
          headingLevel={3}
          icon={SearchX}
          title={t("accounts.detail.notFoundTitle")}
          description={t("accounts.detail.notFoundText")}
        />
      );
    } else if (error.kind === "forbidden") {
      body = <PermissionDenied headingLevel={3} />;
    } else {
      body = (
        <ErrorState
          headingLevel={3}
          onRetry={reload}
          {...errorDescription(error)}
          {...(error.traceId ? { reference: error.traceId } : {})}
        />
      );
    }
  }

  return (
    <Drawer
      open
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <DrawerContent
        title={title}
        {...(description ? { description } : {})}
        {...(media ? { media } : {})}
      >
        {body}
      </DrawerContent>
    </Drawer>
  );
}
