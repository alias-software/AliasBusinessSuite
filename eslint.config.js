// Shared ESLint flat config for the web workspace (ESLint looks it up from each linted file upwards).
import js from "@eslint/js";
import { defineConfig } from "eslint/config";
import reactHooks from "eslint-plugin-react-hooks";
import reactRefresh from "eslint-plugin-react-refresh";
import globals from "globals";
import tseslint from "typescript-eslint";
import alias from "./web/packages/eslint-plugin/src/index.js";

// Product UI code checked by the ALIAS rules.
const uiSources = [
  "web/apps/*/src",
  "web/packages/ui/src",
  "web/packages/ui/brand",
  "web/packages/i18n/src",
];

export default defineConfig(
  {
    // test-results: git-ignored Playwright/QA scratch output; it must never break `pnpm lint` (round 5 Nit-1).
    ignores: ["**/dist/**", "**/coverage/**", "**/node_modules/**", "**/test-results/**"],
  },
  {
    files: ["**/*.{ts,tsx}"],
    extends: [
      js.configs.recommended,
      tseslint.configs.strictTypeChecked,
      tseslint.configs.stylisticTypeChecked,
      reactHooks.configs.flat.recommended,
    ],
    languageOptions: {
      ecmaVersion: 2023,
      globals: globals.browser,
      parserOptions: {
        projectService: true,
        tsconfigRootDir: import.meta.dirname,
      },
    },
    plugins: {
      "react-refresh": reactRefresh,
    },
    rules: {
      "react-refresh/only-export-components": ["error", { allowConstantExport: true }],
      "no-restricted-syntax": [
        "error",
        {
          selector: "JSXAttribute[name.name='dangerouslySetInnerHTML']",
          message:
            "dangerouslySetInnerHTML is forbidden (XSS). Render text, or get a security review.",
        },
      ],
    },
  },
  {
    // ALIAS rules (T07a) for product UI code: RTL-safe logical utilities, design tokens only and
    // translated text. Tests may use literal strings (sample data, assertions).
    files: uiSources.map((dir) => `${dir}/**/*.{ts,tsx}`),
    plugins: { alias },
    rules: {
      "alias/logical-properties": "error",
      "alias/design-tokens": "error",
      "alias/no-literal-ui-text": ["error", { allow: ["ALIAS"] }],
    },
  },
  {
    // Dev-only fixtures (the visual fixture, the fake API `@alias/api-client/fixtures`) are never imported
    // by application code (review SR-2); tests and the dev entry may use them.
    files: ["web/apps/*/src/**/*.{ts,tsx}"],
    ignores: [
      "web/apps/*/src/fixtures/**",
      "web/apps/*/src/**/*.test.{ts,tsx}",
      "web/apps/*/src/test/**",
    ],
    rules: {
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            {
              group: ["**/fixtures", "**/fixtures/**"],
              message: "Dev-only fixtures (src/fixtures) must not be imported by application code.",
            },
          ],
        },
      ],
    },
  },
  {
    files: uiSources.flatMap((dir) => [`${dir}/**/*.test.{ts,tsx}`, `${dir}/test/**/*.{ts,tsx}`]),
    rules: { "alias/no-literal-ui-text": "off" },
  },
);
