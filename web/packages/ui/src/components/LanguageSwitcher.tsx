import {
  isSupportedLocale,
  supportedLocales,
  textDirection,
  useLocale,
  useTranslation,
} from "@alias/i18n";
import * as Menu from "@radix-ui/react-dropdown-menu";
import { Check, Languages } from "lucide-react";
import { cn } from "../cn";
import { Button } from "./Button";
import {
  menuCollisionPadding,
  menuContentClassName,
  menuItemClassName,
  menuLabelClassName,
} from "./menu";

export interface LanguageSwitcherProps {
  readonly className?: string;
}

/**
 * Switches the UI language (fr/en/ar). Each language is shown in its own name and marked with its `lang`
 * (WCAG 3.1.2); choosing Arabic switches the whole page to right-to-left.
 */
export function LanguageSwitcher({ className }: LanguageSwitcherProps) {
  const { t } = useTranslation(["ui", "common"]);
  const { locale, direction, setLocale } = useLocale();
  const current = t(`common:locale.${locale}`);

  return (
    // Not modal (QA F3): a modal menu aria-hides the page while focus stays reachable there
    // (axe aria-hidden-focus), and needs a scroll-lock <style> (CSP, S2). Focus, Escape and outside
    // clicks still behave as a menu.
    <Menu.Root dir={direction} modal={false}>
      <Menu.Trigger asChild>
        <Button
          variant="ghost"
          size="sm"
          // 44 px target at every width (QA round 4 H1); icon only below 768 px, so the header fits.
          className={cn(
            "h-(--alias-shell-header-control-size) min-w-(--alias-shell-header-control-size) px-0 md:px-3",
            className,
          )}
          // Label in name (WCAG 2.5.3, round 5 D3): starts with the language name shown from 768 px.
          aria-label={t("ui:language.change", { language: current })}
          icon={<Languages aria-hidden="true" />}
        >
          <span lang={locale} className="hidden md:inline">
            {current}
          </span>
        </Button>
      </Menu.Trigger>
      <Menu.Portal>
        <Menu.Content
          align="end"
          sideOffset={4}
          collisionPadding={menuCollisionPadding}
          className={menuContentClassName}
        >
          <Menu.Label className={menuLabelClassName}>{t("common:locale.label")}</Menu.Label>
          <Menu.RadioGroup
            value={locale}
            onValueChange={(value) => {
              if (isSupportedLocale(value)) void setLocale(value);
            }}
          >
            {supportedLocales.map((option) => (
              <Menu.RadioItem
                key={option}
                value={option}
                lang={option}
                dir={textDirection(option)}
                className={menuItemClassName}
              >
                <span className="flex size-4 items-center justify-center">
                  <Menu.ItemIndicator>
                    <Check aria-hidden="true" className="size-4" />
                  </Menu.ItemIndicator>
                </span>
                {t(`common:locale.${option}`)}
              </Menu.RadioItem>
            ))}
          </Menu.RadioGroup>
        </Menu.Content>
      </Menu.Portal>
    </Menu.Root>
  );
}
