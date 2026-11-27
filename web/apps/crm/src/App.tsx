import { defaultLocale, textDirection } from "@alias/i18n";

/** Minimal application root. Screens, routing and the design system arrive with M1 day 7 (T07). */
export function App() {
  return (
    <main lang={defaultLocale} dir={textDirection(defaultLocale)}>
      <h1>ALIAS CRM</h1>
    </main>
  );
}
