// @ts-check
/**
 * alias/no-literal-ui-text — every user-visible string goes through i18n (fr/en/ar). Reports text that
 * contains letters in:
 *   - JSX text and JSX child expressions: `<p>Texte</p>`, `{"Texte"}`, `` {`Texte`} ``, `{ok ? "Oui" : "Non"}`;
 *   - user-visible attributes of DOM elements and text props of components (`aria-label`, `title`,
 *     `placeholder`, `alt`, `label`, `description`, `hint`, `caption`, `header`, `message`, …).
 * Template literals with expressions are not reported (they usually wrap t() calls). Brand names and other
 * untranslatable words can be allowed with the `allow` option.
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
  // Text props of the ALIAS components and common component conventions.
  "description",
  "hint",
  "caption",
  "header",
  "heading",
  "message",
  "text",
  "subtitle",
  "tooltip",
  "emptyLabel",
  "loadingLabel",
]);

const letters = /\p{L}/u;

/**
 * String values a JSX expression can show directly: literals, template literals without expressions, and
 * the branches of conditional / logical expressions.
 * @param {any} expression
 * @returns {Array<{ node: any; text: string }>}
 */
function literalTexts(expression) {
  if (!expression) return [];
  switch (expression.type) {
    case "Literal":
      return typeof expression.value === "string"
        ? [{ node: expression, text: expression.value }]
        : [];
    case "TemplateLiteral":
      return expression.expressions.length === 0
        ? [
            {
              node: expression,
              text: expression.quasis.map((/** @type {any} */ q) => q.value.cooked ?? "").join(""),
            },
          ]
        : [];
    case "ConditionalExpression":
      return [...literalTexts(expression.consequent), ...literalTexts(expression.alternate)];
    case "LogicalExpression":
      return literalTexts(expression.right);
    default:
      return [];
  }
}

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
     * @param {any} node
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
      JSXExpressionContainer(node) {
        // Children only; attribute values are handled below.
        if (node.parent?.type !== "JSXElement" && node.parent?.type !== "JSXFragment") return;
        for (const { node: textNode, text } of literalTexts(node.expression)) check(textNode, text);
      },
      /** @param {any} node */
      JSXAttribute(node) {
        const name = node.name?.name;
        if (typeof name !== "string" || !visibleAttributes.has(name)) return;
        const value = node.value;
        if (value?.type === "Literal" && typeof value.value === "string") check(value, value.value);
        if (value?.type === "JSXExpressionContainer") {
          for (const { node: textNode, text } of literalTexts(value.expression))
            check(textNode, text);
        }
      },
    };
  },
};
