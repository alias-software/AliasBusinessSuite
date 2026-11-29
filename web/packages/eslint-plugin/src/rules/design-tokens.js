// @ts-check
/**
 * alias/design-tokens — components use the ALIAS design tokens (docs/design/TOKENS.md), never hard-coded
 * colours or lengths: no default Tailwind palette utilities (`bg-red-500`, `text-white`), no arbitrary colour
 * values (`bg-[#0369a1]`, `text-[rgb(…)]`), no arbitrary pixel/rem lengths (`p-[13px]`), and no colour
 * literals in inline styles. Token references such as `h-(--alias-control-height-md)` are allowed.
 */
import { classTokens, onClassStrings } from "../class-contexts.js";

const palette =
  "slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose|black|white";
const colorUtilities =
  "bg|text|border(?:-[xytrblse])?|ring|ring-offset|outline|fill|stroke|divide|from|via|to|shadow|accent|caret|decoration|placeholder|inset-shadow|inset-ring";

const paletteUtility = new RegExp(`^(?:${colorUtilities})-(?:${palette})(?:-\\d+)?(?:/\\d+)?$`);
const colorLiteral = /#[0-9a-f]{3,8}\b|\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\(/i;
const arbitraryValue = /\[([^\]]*)\]/;
const hardLength = /(?:^|[^\w-])-?\d*\.?\d+(?:px|rem|em)\b/;

/**
 * @param {string} utility
 * @returns {"palette" | "color" | "length" | undefined}
 */
export function tokenViolation(utility) {
  if (paletteUtility.test(utility)) return "palette";
  const arbitrary = utility.match(arbitraryValue);
  if (arbitrary) {
    // In Tailwind arbitrary values `_` stands for a space: `calc(100dvh_-_2rem)` contains `2rem`.
    const value = (arbitrary[1] ?? "").replaceAll("_", " ");
    if (colorLiteral.test(value)) return "color";
    if (hardLength.test(value)) return "length";
  }
  return undefined;
}

/** @type {import("eslint").Rule.RuleModule} */
export default {
  meta: {
    type: "problem",
    docs: { description: "Use ALIAS design tokens instead of hard-coded colours and lengths." },
    schema: [],
    messages: {
      palette:
        "'{{token}}' uses the default Tailwind palette; use a semantic token utility (bg-surface, text-fg, bg-action, …).",
      color:
        "'{{token}}' hard-codes a colour; add or use a semantic token in tokens.css (docs/design/TOKENS.md).",
      length:
        "'{{token}}' hard-codes a length; use the spacing scale or a component token, e.g. h-(--alias-control-height-md).",
      styleColor:
        "Inline style '{{key}}' hard-codes a colour; use a token, e.g. 'var(--alias-color-fg)'.",
    },
  },
  create(context) {
    const classListener = onClassStrings(context, (node, value) => {
      for (const { raw, utility } of classTokens(value)) {
        const violation = tokenViolation(utility);
        if (violation) context.report({ node, messageId: violation, data: { token: raw } });
      }
    });
    return {
      ...classListener,
      /** @param {any} node */
      JSXAttribute(node) {
        classListener.JSXAttribute?.(node);
        const attribute = /** @type {any} */ (node);
        if (attribute.name?.name !== "style") return;
        const expression = attribute.value?.expression;
        if (expression?.type !== "ObjectExpression") return;
        for (const property of expression.properties) {
          if (property.type !== "Property") continue;
          const value = property.value;
          const text =
            value.type === "Literal" && typeof value.value === "string"
              ? value.value
              : value.type === "TemplateLiteral"
                ? value.quasis.map((/** @type {any} */ q) => q.value.raw).join("")
                : "";
          if (colorLiteral.test(text)) {
            const key = property.key.type === "Identifier" ? property.key.name : "style";
            context.report({ node: property, messageId: "styleColor", data: { key } });
          }
        }
      },
    };
  },
};
