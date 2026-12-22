import { useLocale, useTranslation } from "@alias/i18n";
import * as Menu from "@radix-ui/react-dropdown-menu";
import { Building2, Check, ChevronsUpDown } from "lucide-react";
import { cn } from "../cn";
import { Button } from "./Button";
import { menuContentClassName, menuItemClassName, menuLabelClassName } from "./menu";

export interface CompanyOption {
  readonly id: string;
  /** Company name (data, not translated). */
  readonly name: string;
  /** Optional second line, e.g. the ERP company code. */
  readonly detail?: string;
}

export interface CompanySwitcherProps {
  /** Companies the user belongs to (from the API, T07b). */
  readonly companies: readonly CompanyOption[];
  readonly currentId: string | undefined;
  readonly onSelect: (companyId: string) => void;
  readonly loading?: boolean;
  readonly className?: string;
}

/**
 * View component for the company switcher (ADR-0004: the active company scopes every request). Props
 * only: the data and the switch request are wired to the API in T07b. One company: shown without a menu.
 */
export function CompanySwitcher(props: CompanySwitcherProps) {
  const { t } = useTranslation("ui");
  return (
    <>
      {/* Persistent live region: announces the loading state without being re-inserted with its text. */}
      <span role="status" className="sr-only">
        {props.loading ? t("company.loading") : ""}
      </span>
      <CompanySwitcherView {...props} />
    </>
  );
}

function CompanySwitcherView({
  companies,
  currentId,
  onSelect,
  loading = false,
  className,
}: CompanySwitcherProps) {
  const { t } = useTranslation("ui");
  const { direction } = useLocale();
  const current = companies.find((company) => company.id === currentId);
  const staticClass = cn(
    "inline-flex h-(--alias-control-height-sm) min-w-0 items-center gap-2 px-2 text-sm text-fg-muted",
    className,
  );

  if (loading) {
    return (
      <span className={staticClass}>
        <Building2 aria-hidden="true" className="size-4 shrink-0" />
        <span
          aria-hidden="true"
          className="h-3 w-24 animate-pulse rounded-control bg-surface-sunken"
        />
      </span>
    );
  }

  if (companies.length === 0) {
    return (
      <span className={staticClass}>
        <Building2 aria-hidden="true" className="size-4 shrink-0" />
        {t("company.none")}
      </span>
    );
  }

  if (companies.length === 1 && current) {
    return (
      <span className={cn(staticClass, "text-fg")}>
        <Building2 aria-hidden="true" className="size-4 shrink-0" />
        <span className="sr-only">{t("company.current", { company: current.name })}</span>
        <span
          aria-hidden="true"
          title={current.name}
          className="max-w-(--alias-company-switcher-name-max-width-wide) truncate"
        >
          {current.name}
        </span>
      </span>
    );
  }

  const currentName = current?.name ?? t("company.label");
  return (
    // Not modal (QA F3): a modal menu aria-hides the page while focus stays reachable there
    // (axe aria-hidden-focus), and needs a scroll-lock <style> (CSP, S2). Focus, Escape and outside
    // clicks still behave as a menu.
    <Menu.Root dir={direction} modal={false}>
      <Menu.Trigger asChild>
        <Button
          variant="secondary"
          size="md"
          className={cn("min-w-0 px-3", className)}
          aria-label={t("company.change", { company: currentName })}
          icon={<Building2 aria-hidden="true" />}
        >
          {/* Visible at every width (QA F4): on a phone the active company is truncated, never hidden. */}
          <span
            title={currentName}
            className="max-w-(--alias-company-switcher-name-max-width) truncate sm:max-w-(--alias-company-switcher-name-max-width-wide)"
          >
            {currentName}
          </span>
          <ChevronsUpDown aria-hidden="true" className="text-fg-muted" />
        </Button>
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Content align="end" sideOffset={4} className={menuContentClassName}>
          <Menu.Label className={menuLabelClassName}>{t("company.label")}</Menu.Label>
          <Menu.RadioGroup
            value={currentId ?? ""}
            onValueChange={(value) => {
              if (value !== currentId) onSelect(value);
            }}
          >
            {companies.map((company) => (
              <Menu.RadioItem key={company.id} value={company.id} className={menuItemClassName}>
                <span className="flex size-4 shrink-0 items-center justify-center">
                  <Menu.ItemIndicator>
                    <Check aria-hidden="true" className="size-4" />
                  </Menu.ItemIndicator>
                </span>
                <span className="flex min-w-0 flex-col py-1.5">
                  <span title={company.name} className="truncate">
                    {company.name}
                  </span>
                  {company.detail ? (
                    <span className="truncate text-xs font-normal text-fg-muted">
                      {company.detail}
                    </span>
                  ) : null}
                </span>
              </Menu.RadioItem>
            ))}
          </Menu.RadioGroup>
        </Menu.Content>
      </Menu.Portal>
    </Menu.Root>
  );
}
