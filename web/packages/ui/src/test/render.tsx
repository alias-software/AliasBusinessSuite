import { createI18n, I18nProvider, type Locale } from "@alias/i18n";
import { render, type RenderResult } from "@testing-library/react";
import type { ReactElement, ReactNode } from "react";
import { uiResources } from "../i18n";

export interface RenderOptions {
  readonly locale?: Locale;
}

/**
 * Renders inside the ALIAS i18n provider (French by default). A translation key that does not exist in any
 * locale throws, so a test fails instead of showing the raw key.
 */
export function renderWithI18n(
  ui: ReactElement,
  { locale = "fr" }: RenderOptions = {},
): RenderResult {
  const i18n = createI18n({
    locale,
    resources: [uiResources],
    onMissingKey: (missingLocale, namespace, key) => {
      throw new Error(`Missing translation ${missingLocale}:${namespace}:${key}`);
    },
  });
  // As a wrapper, so `rerender` keeps the provider.
  const wrapper = ({ children }: { readonly children: ReactNode }) => (
    <I18nProvider i18n={i18n}>{children}</I18nProvider>
  );
  return render(ui, { wrapper });
}
