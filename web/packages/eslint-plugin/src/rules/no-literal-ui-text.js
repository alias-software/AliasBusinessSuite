// @ts-check
/**
 * alias/no-literal-ui-text — every user-visible string goes through i18n (fr/en/ar). Reports JSX text and
 * user-visible string attributes (`aria-label`, `title`, `placeholder`, `alt`, …) that contain letters.
 * Brand names and other untranslatable words can be allowed with the `allow` option.
 */

const visibleAttributes = new Set([
  "aria-label",
  "aria-description",
  "aria-placeholder",
  "aria-roledescription",
  "aria-valuetext",
  "title",
  "placeholder",
  "alt",
  "label",
]);

const letters = /\p{L}/u;

/** @type {import("eslint").Rule.RuleModule} */
export default {
  meta: {
    type: "problem",
    docs: { description: "Forbid untranslated user-visible text in JSX (use i18n keys)." },
    schema: [
      {
        type: "object",
        properties: { allow: { type: "array", items: { type: "string" } } },
        additionalProperties: false,
      },
    ],
    messages: {
      literal:
        "User-visible text '{{text}}' must come from i18n (t('…')) with fr, en and ar entries.",
    },
  },
  create(context) {
    const options = /** @type {{ allow?: string[] } | undefined} */ (context.options[0]);
    const allow = new Set(options?.allow ?? []);
    /**
     * @param {import("eslint").Rule.Node} node
     * @param {string} raw
     */
    const check = (node, raw) => {
      const text = raw.trim();
      if (text.length === 0 || !letters.test(text) || allow.has(text)) return;
      context.report({ node, messageId: "literal", data: { text: text.slice(0, 40) } });
    };
    return {
      /** @param {any} node */
      JSXText(node) {
        check(node, String(node.value));
      },
      /** @param {any} node */
      JSXAttribute(node) {
        const attribute = /** @type {any} */ (node);
        const name = attribute.name?.name;
        if (typeof name !== "string" || !visibleAttributes.has(name)) return;
        const value = attribute.value;
        if (value?.type === "Literal" && typeof value.value === "string") check(value, value.value);
        if (
          value?.type === "JSXExpressionContainer" &&
          value.expression.type === "Literal" &&
          typeof value.expression.value === "string"
        ) {
          check(value.expression, value.expression.value);
        }
      },
    };
  },
};
