// @ts-check
/**
 * alias/logical-properties — RTL safety (ADR-0009): forbid physical-direction Tailwind utilities and inline
 * styles; use logical ones (`ms-`, `me-`, `ps-`, `pe-`, `start-`, `end-`, `text-start`, `border-s`, …) so
 * the Arabic layout mirrors automatically.
 */
import { classTokens, onClassStrings } from "../class-contexts.js";

/** @type {Array<[RegExp, (match: RegExpMatchArray) => string]>} */
const physicalUtilities = [
  // margin / padding / scroll margin / scroll padding: ml- mr- pl- pr- scroll-ml- …
  [/^(scroll-)?([mp])([lr])(-|$)/, (m) => `${m[1] ?? ""}${m[2]}${m[3] === "l" ? "s" : "e"}-`],
  // inset: left- right-
  [/^(left|right)-/, (m) => (m[1] === "left" ? "start-" : "end-")],
  // text alignment, floats and clears
  [/^(text|float|clear)-(left|right)$/, (m) => `${m[1]}-${m[2] === "left" ? "start" : "end"}`],
  // borders: border-l, border-r-2, border-l-border
  [/^border-([lr])(-|$)/, (m) => `border-${m[1] === "l" ? "s" : "e"}${m[2]}`],
  // radii: rounded-l, rounded-tr-md, …
  [
    /^rounded-([lr]|[tb][lr])(-|$)/,
    (m) => {
      const map = { l: "s", r: "e", tl: "ss", tr: "se", bl: "es", br: "ee" };
      return `rounded-${map[/** @type {keyof typeof map} */ (m[1])]}${m[2]}`;
    },
  ],
  // transform origin and background position
  [/^(origin|bg)-(.*-)?(left|right)(-|$)/, () => "a direction-neutral value or an rtl: variant"],
  // arbitrary properties: [margin-left:…], [left:…], [border-right-width:…]
  [
    /^\[(margin|padding|border|inset|scroll-margin|scroll-padding)-(left|right)|^\[(left|right):/,
    () => "the logical CSS property (margin-inline-start, inset-inline-end, …)",
  ],
];

const physicalStyleKeys = new Map([
  ["marginLeft", "marginInlineStart"],
  ["marginRight", "marginInlineEnd"],
  ["paddingLeft", "paddingInlineStart"],
  ["paddingRight", "paddingInlineEnd"],
  ["left", "insetInlineStart"],
  ["right", "insetInlineEnd"],
  ["borderLeft", "borderInlineStart"],
  ["borderRight", "borderInlineEnd"],
  ["borderLeftWidth", "borderInlineStartWidth"],
  ["borderRightWidth", "borderInlineEndWidth"],
  ["borderLeftColor", "borderInlineStartColor"],
  ["borderRightColor", "borderInlineEndColor"],
  ["borderTopLeftRadius", "borderStartStartRadius"],
  ["borderTopRightRadius", "borderStartEndRadius"],
  ["borderBottomLeftRadius", "borderEndStartRadius"],
  ["borderBottomRightRadius", "borderEndEndRadius"],
]);

/**
 * @param {string} utility
 * @returns {string | undefined} suggested replacement when the utility is physical
 */
export function physicalReplacement(utility) {
  for (const [pattern, replace] of physicalUtilities) {
    const match = utility.match(pattern);
    if (match) return replace(match);
  }
  return undefined;
}

/** @type {import("eslint").Rule.RuleModule} */
export default {
  meta: {
    type: "problem",
    docs: {
      description:
        "Forbid physical-direction Tailwind utilities and inline styles (use logical ones for RTL).",
    },
    schema: [],
    messages: {
      physicalClass:
        "'{{token}}' is a physical-direction utility and breaks the Arabic (RTL) layout; use {{replacement}} instead.",
      physicalStyle:
        "Inline style '{{key}}' is physical and breaks the Arabic (RTL) layout; use '{{replacement}}'.",
      physicalTextAlign:
        "textAlign '{{value}}' is physical and breaks the Arabic (RTL) layout; use 'start' or 'end'.",
    },
  },
  create(context) {
    const classListener = onClassStrings(context, (node, value) => {
      for (const { raw, utility } of classTokens(value)) {
        const replacement = physicalReplacement(utility);
        if (replacement) {
          context.report({
            node,
            messageId: "physicalClass",
            // Utility prefixes are quoted; explanations ("the logical CSS property …") are not.
            data: { token: raw, replacement: replacement.includes(" ") ? replacement : `'${replacement}'` },
          });
        }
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
          const key =
            property.key.type === "Identifier"
              ? property.key.name
              : property.key.type === "Literal"
                ? String(property.key.value)
                : "";
          const replacement = physicalStyleKeys.get(key);
          if (replacement) {
            context.report({
              node: property,
              messageId: "physicalStyle",
              data: { key, replacement },
            });
          }
          if (
            key === "textAlign" &&
            property.value.type === "Literal" &&
            (property.value.value === "left" || property.value.value === "right")
          ) {
            context.report({
              node: property,
              messageId: "physicalTextAlign",
              data: { value: String(property.value.value) },
            });
          }
        }
      },
    };
  },
};
