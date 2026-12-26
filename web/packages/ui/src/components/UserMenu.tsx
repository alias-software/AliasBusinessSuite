import { useLocale, useTranslation } from "@alias/i18n";
import * as Menu from "@radix-ui/react-dropdown-menu";
import { Check, ChevronDown, LogOut, SlidersHorizontal } from "lucide-react";
import { cn } from "../cn";
import { buttonClassName } from "./button-styles";
import { densities, isDensity, useDensity } from "./density-context";
import {
  menuCollisionPadding,
  menuContentClassName,
  menuItemClassName,
  menuLabelClassName,
} from "./menu";
import { initialsOf } from "./initials";
import { Monogram } from "./Monogram";

export interface UserMenuUser {
  /** Display name (data). */
  readonly name: string;
  /** Second line, e.g. the role (translated or data). */
  readonly detail?: string;
}

export interface UserMenuProps {
  /** Signed-in user; without one (before sign-in, T07b) the trigger is a "Display preferences" button. */
  readonly user?: UserMenuUser | undefined;
  /** Shows a "Sign out" item at the end of the menu (signed-in user). */
  readonly onSignOut?: (() => void) | undefined;
  readonly className?: string;
}

/**
 * User menu at the end of the header: the user's name and initials, and the display preferences — row
 * density (comfortable / compact, owner decision D-26), remembered per user by `DensityProvider` — and,
 * with `onSignOut`, the sign-out action.
 * Keyboard: Enter/Space/ArrowDown open it, arrows move, Enter chooses, Escape closes (Radix menu).
 */
export function UserMenu({ user, onSignOut, className }: UserMenuProps) {
  const { t } = useTranslation("ui");
  const { direction } = useLocale();
  const { density, setDensity } = useDensity();
  const initials = user ? initialsOf(user.name) : "";

  return (
    // Not modal (QA F3): a modal menu aria-hides the page while focus stays reachable there
    // (axe aria-hidden-focus), and needs a scroll-lock <style> (CSP, S2). Focus, Escape and outside
    // clicks still behave as a menu.
    <Menu.Root dir={direction} modal={false}>
      <Menu.Trigger
        className={buttonClassName(
          "ghost",
          "md",
          // 44 px target at every width and density (QA round 4 H1); the name is shown from 1024 px.
          cn(
            "h-(--alias-shell-header-control-size) min-w-(--alias-shell-header-control-size)",
            user ? "gap-2.5 px-1.5" : "px-0",
            className,
          ),
        )}
        {...(user
          ? {}
          : { "aria-label": t("userMenu.preferences"), title: t("userMenu.preferences") })}
      >
        {user ? (
          <>
            {/* Label in name (WCAG 2.5.3, review F7, round 5 D3/D5): the accessible name starts with the
                visible text — "NB – Nadia Berrada, Commercial, menu utilisateur" below 1024 px (initials
                only), "Nadia Berrada, Commercial, menu utilisateur" from 1024 px (name and role). One
                hidden string with its own separators; the visible name and role repeat it (aria-hidden). */}
            {initials === "" ? null : (
              <>
                <span className="sr-only lg:hidden">{t("initials.prefix", { initials })}</span>{" "}
              </>
            )}
            <span className="sr-only">
              {user.detail
                ? t("userMenu.labelWithDetail", { name: user.name, detail: user.detail })
                : t("userMenu.label", { name: user.name })}
            </span>
            <span
              aria-hidden="true"
              className="hidden flex-col items-end text-end leading-4 lg:flex"
            >
              <bdi className="text-sm font-semibold">{user.name}</bdi>
              {user.detail ? (
                <bdi className="text-xs font-normal text-fg-muted">{user.detail}</bdi>
              ) : null}
            </span>
            <Monogram initials={initials} name={user.name} shape="round" size="md" />
            <ChevronDown aria-hidden="true" className="hidden text-fg-muted lg:block" />
          </>
        ) : (
          <SlidersHorizontal aria-hidden="true" />
        )}
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Content
          align="end"
          sideOffset={6}
          collisionPadding={menuCollisionPadding}
          className={menuContentClassName}
        >
          <Menu.Label className={menuLabelClassName}>{t("density.label")}</Menu.Label>
          <Menu.RadioGroup
            value={density}
            onValueChange={(value) => {
              if (isDensity(value)) setDensity(value);
            }}
          >
            {densities.map((option) => (
              <Menu.RadioItem key={option} value={option} className={menuItemClassName}>
                <span className="flex size-4 shrink-0 items-center justify-center">
                  <Menu.ItemIndicator>
                    <Check aria-hidden="true" className="size-4" />
                  </Menu.ItemIndicator>
                </span>
                <span className="flex min-w-0 flex-col py-1.5">
                  <span>{t(`density.${option}`)}</span>
                  <span className="text-xs font-normal text-fg-muted">
                    {t(`density.${option}Hint`)}
                  </span>
                </span>
              </Menu.RadioItem>
            ))}
          </Menu.RadioGroup>
          {onSignOut ? (
            <>
              <Menu.Separator className="-mx-1.5 my-1.5 h-px bg-border" />
              <Menu.Item className={menuItemClassName} onSelect={onSignOut}>
                <LogOut aria-hidden="true" className="size-4 shrink-0 rtl:-scale-x-100" />
                {t("userMenu.signOut")}
              </Menu.Item>
            </>
          ) : null}
        </Menu.Content>
      </Menu.Portal>
    </Menu.Root>
  );
}
