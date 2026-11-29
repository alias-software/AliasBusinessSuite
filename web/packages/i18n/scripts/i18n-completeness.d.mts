// Types for the i18n completeness gate (i18n-completeness.mjs), used by its unit tests.
export declare const requiredLocales: readonly string[];

export declare function checkBundle(
  bundle: Readonly<Record<string, Readonly<Record<string, unknown>>>>,
  label: string,
): { problems: string[]; keyCount: number; namespaces: string[] };

export declare function findLocaleDirectories(root: string): string[];

export declare function readBundle(localesDir: string): Record<string, Record<string, unknown>>;
