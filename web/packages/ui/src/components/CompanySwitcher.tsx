import { isolateText, useLocale, useTranslation } from "@alias/i18n";
import * as Menu from "@radix-ui/react-dropdown-menu";
import { Building2, Check, ChevronsUpDown } from "lucide-react";
import { cn } from "../cn";
import { Button } from "./Button";
import {
  menuCollisionPadding,
  menuContentClassName,
  menuItemClassName,
  menuLabelClassName,
} from "./menu";
import { initialsOf } from "./initials";
import { Monogram } from "./Monogram";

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
 *
 * Responsive (QA round 4 H1/L1): below 640 px the active company is its arch monogram in a 44 px target, so
 * the language switcher and the user menu always fit in the header; from 640 px the icon and the name
 * (capped by `--alias-company-switcher-name-max-width`, truncated with the full name in its `title`). The
 * full name is always in the accessible name and in the menu, where long names wrap (round 5 D2).
 * Label in name (WCAG 2.5.3, round 5 D3): the accessible name starts with the visible text — "AD – Atlas
 * Démo SARL, changer de société" below 640 px, "Atlas Démo SARL, changer de société" from 640 px.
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
      // 44 px slot below 640 px, like the loaded switcher (no width jump; review round 5 Nit-2).
      <span
        data-slot="company-loading"
        className={cn(
          staticClass,
          "w-(--alias-shell-header-control-size) justify-center sm:w-auto sm:justify-start",
        )}
      >
        <Building2 aria-hidden="true" className="size-4 shrink-0" />
        {/* From 640 px only: below it the slot is the 44 px monogram width (round 4 H1). */}
        <span
          aria-hidden="true"
          className="hidden h-3 w-24 animate-pulse rounded-control bg-surface-sunken sm:block"
        />
      </span>
    );
  }

  if (companies.length === 0) {
    return (
      // Icon only below 640 px (round 4 H1: the language switcher and user menu must fit); the text is
      // kept for assistive technology and in the title.
      <span title={t("company.none")} className={staticClass}>
        <Building2 aria-hidden="true" className="size-4 shrink-0" />
        <span className="sr-only sm:not-sr-only sm:max-w-(--alias-company-switcher-name-max-width) sm:truncate">
          {t("company.none")}
        </span>
      </span>
    );
  }

  if (companies.length === 1 && current) {
    return (
      <span
        title={isolateText(current.name)}
        className={cn(staticClass, "h-(--alias-shell-header-control-size) px-0 text-fg sm:px-2")}
      >
        <Building2 aria-hidden="true" className="hidden size-4 shrink-0 sm:block" />
        <Monogram name={current.name} shape="arch" size="md" className="sm:hidden" />
        <span className="sr-only">{t("company.current", { company: current.name })}</span>
        <bdi
          aria-hidden="true"
          className="hidden max-w-(--alias-company-switcher-name-max-width) truncate sm:inline"
        >
          {current.name}
        </bdi>
      </span>
    );
  }

  const currentName = current?.name ?? t("company.label");
  const initials = initialsOf(currentName);
  return (
    // Not modal (QA F3): a modal menu aria-hides the page while focus stays reachable there
    // (axe aria-hidden-focus), and needs a scroll-lock <style> (CSP, S2). Focus, Escape and outside
    // clicks still behave as a menu.
    <Menu.Root dir={direction} modal={false}>
      <Menu.Trigger asChild>
        <Button
          variant="secondary"
          size="md"
          className={cn(
            "h-(--alias-shell-header-control-size) w-(--alias-shell-header-control-size) px-0 sm:w-auto sm:px-3",
            className,
          )}
        >
          {/* Phone: the company monogram (initials; an icon when there are none); from 640 px: icon, name,
              chevron. Named by its content, not aria-label: "AD –" (phone only) + the full label; the
              visible name is aria-hidden because the label repeats it. No button-level title: it would
              become the description and read the name twice (round 5 L-2); the name span has the tooltip. */}
          <Monogram
            initials={initials}
            name={currentName}
            shape="arch"
            size="md"
            className="sm:hidden"
          />
          <Building2 aria-hidden="true" className="max-sm:hidden" />
          {initials === "" ? null : (
            <>
              <span className="sr-only sm:hidden">{t("initials.prefix", { initials })}</span>{" "}
            </>
          )}
          <span className="sr-only">{t("company.change", { company: currentName })}</span>
          <bdi
            aria-hidden="true"
            title={currentName}
            className="hidden max-w-(--alias-company-switcher-name-max-width) truncate sm:inline"
          >
            {currentName}
          </bdi>
          <ChevronsUpDown aria-hidden="true" className="text-fg-muted max-sm:hidden" />
        </Button>
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Content
          align="end"
          sideOffset={4}
          collisionPadding={menuCollisionPadding}
          className={menuContentClassName}
        >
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
                {/* Full names, wrapped (round 5 D2): below 640 px the menu is the only place they show. Each keeps
                    its own direction; `items-start` keeps them at the menu's start edge, under each other. */}
                <span className="flex min-w-0 flex-col items-start py-1.5">
                  <bdi className="max-w-full wrap-break-word">{company.name}</bdi>
                  {company.detail ? (
                    <bdi className="max-w-full text-xs font-normal wrap-break-word text-fg-muted">
                      {company.detail}
                    </bdi>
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
