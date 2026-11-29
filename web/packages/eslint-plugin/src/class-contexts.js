// @ts-check
/**
 * Shared helpers: find the string parts of Tailwind class lists in a file and split them into class tokens.
 *
 * A "class context" is:
 *   - a JSX `className` / `class` attribute value,
 *   - the arguments of a class helper call (`cn`, `clsx`, `twMerge`, `cva`, `tv`),
 *   - the initialiser of a variable or property whose name ends in `className(s)` / `classes`.
 * Every string literal and template-literal chunk inside such a context is checked (including nested
 * conditionals, arrays and objects such as variant maps).
 */

/** @typedef {import("eslint").Rule.RuleContext} RuleContext */
/** @typedef {import("eslint").Rule.Node} Node */

const classHelpers = new Set(["cn", "clsx", "twMerge", "cva", "tv", "classNames"]);
const classNamePattern = /(?:^|[a-z])(?:classnames?|classes)$/i;

/**
 * @param {unknown} value
 * @returns {value is Node}
 */
function isNode(value) {
  return typeof value === "object" && value !== null && "type" in value;
}

/**
 * Collects the string literals and template chunks below `root`.
 * @param {Node} root
 * @returns {Array<{ node: Node; value: string }>}
 */
function collectStrings(root) {
  /** @type {Array<{ node: Node; value: string }>} */
  const found = [];
  /** @param {Node} node */
  const visit = (node) => {
    if (node.type === "Literal" && typeof node.value === "string") {
      found.push({ node, value: node.value });
      return;
    }
    if (node.type === "TemplateElement") {
      found.push({ node, value: node.value.cooked ?? node.value.raw });
      return;
    }
    // Object keys of variant maps are names, not classes: only visit the values.
    if (node.type === "Property") {
      visit(/** @type {Node} */ (node.value));
      return;
    }
    for (const [key, child] of Object.entries(node)) {
      if (key === "parent") continue;
      if (Array.isArray(child)) {
        for (const item of child) if (isNode(item)) visit(item);
      } else if (isNode(child)) {
        visit(child);
      }
    }
  };
  visit(root);
  return found;
}

/**
 * Splits a class string into tokens and strips variants (`md:`, `hover:`, `rtl:`), the important flag and
 * the negative prefix, so `md:hover:!-ml-2` is checked as `ml-2`.
 * Variant separators inside arbitrary values (`[margin-left:2px]`) are kept.
 * @param {string} value
 * @returns {Array<{ raw: string; utility: string }>}
 */
export function classTokens(value) {
  return value
    .split(/\s+/)
    .filter((raw) => raw.length > 0)
    .map((raw) => {
      let utility = raw;
      // Remove variant prefixes that are outside square brackets.
      let depth = 0;
      let lastColon = -1;
      for (let i = 0; i < utility.length; i += 1) {
        const ch = utility[i];
        if (ch === "[" || ch === "(") depth += 1;
        else if (ch === "]" || ch === ")") depth -= 1;
        else if (ch === ":" && depth === 0) lastColon = i;
      }
      utility = utility.slice(lastColon + 1);
      utility = utility.replace(/^!/, "").replace(/!$/, "").replace(/^-/, "");
      return { raw, utility };
    });
}

/**
 * Calls `check(node, value)` for every string inside a class context of the file.
 * @param {RuleContext} context
 * @param {(node: Node, value: string) => void} check
 * @returns {Record<string, (node: any) => void>}
 */
export function onClassStrings(context, check) {
  void context;
  // A string can sit in two contexts at once (`className={cn("…")}`): check it once.
  /** @type {WeakSet<Node>} */
  const seen = new WeakSet();
  /** @param {Node | null | undefined} node */
  const inspect = (node) => {
    if (!node) return;
    for (const { node: stringNode, value } of collectStrings(node)) {
      if (seen.has(stringNode)) continue;
      seen.add(stringNode);
      check(stringNode, value);
    }
  };
  return {
    JSXAttribute(node) {
      const attribute = /** @type {any} */ (node);
      const name = attribute.name?.type === "JSXIdentifier" ? attribute.name.name : undefined;
      if (name === "className" || name === "class") inspect(attribute.value);
    },
    CallExpression(node) {
      const callee = node.callee;
      const name =
        callee.type === "Identifier"
          ? callee.name
          : callee.type === "MemberExpression" && callee.property.type === "Identifier"
            ? callee.property.name
            : undefined;
      if (name && classHelpers.has(name)) {
        for (const argument of node.arguments) inspect(/** @type {Node} */ (argument));
      }
    },
    VariableDeclarator(node) {
      if (node.id.type === "Identifier" && classNamePattern.test(node.id.name)) inspect(node.init);
    },
    Property(node) {
      const key = node.key;
      const name =
        key.type === "Identifier" ? key.name : key.type === "Literal" ? String(key.value) : "";
      if (classNamePattern.test(name)) inspect(/** @type {Node} */ (node.value));
    },
  };
}
