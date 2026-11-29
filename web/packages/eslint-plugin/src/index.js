// @ts-check
/**
 * ALIAS ESLint rules for the web workspace (T07a): RTL-safe logical utilities, design tokens only and
 * translated UI text. Used by the root eslint.config.js for application and UI code.
 */
import designTokens from "./rules/design-tokens.js";
import logicalProperties from "./rules/logical-properties.js";
import noLiteralUiText from "./rules/no-literal-ui-text.js";

/** @type {import("eslint").ESLint.Plugin} */
const plugin = {
  meta: { name: "@alias/eslint-plugin", version: "0.0.0" },
  rules: {
    "logical-properties": logicalProperties,
    "design-tokens": designTokens,
    "no-literal-ui-text": noLiteralUiText,
  },
};

export default plugin;
