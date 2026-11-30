// @ts-check
/**
 * Shared helpers: find the string parts of Tailwind class lists in a file and split them into class tokens.
 *
 * A "class context" is:
 *   - a JSX `className` / `class` attribute value,
 *   - the arguments of a class helper call (`cn`, `clsx`, `twMerge`, `cva`, `tv`),
 *   - the initialiser of a variable or property whose name ends in `className(s)` / `classes`.
 * Every string literal and template-literal chunk inside such a context is checked (including nested
 * conditionals, arrays and objects such as variant maps). Identifiers used in a context are resolved to
 * their `const` initialiser in the same file (`cn(base, variants[size])` checks `base` and `variants`), so
 * class strings cannot escape the rules through a local constant (review M-1). Imported constants are not
 * followed: shared class strings must live in a file whose constant names end in `className(s)`/`classes`,
 * or be passed through `cn()` in the file that defines them.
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

const comparisonOperators = new Set([
  "===",
  "!==",
  "==",
  "!=",
  "<",
  ">",
  "<=",
  ">=",
  "in",
  "instanceof",
]);

// Initialisers worth following: class strings and the containers/expressions that build them.
const resolvableInit = new Set([
  "Literal",
  "TemplateLiteral",
  "ObjectExpression",
  "ArrayExpression",
  "ConditionalExpression",
  "LogicalExpression",
  "BinaryExpression",
  "TSAsExpression",
  "TSSatisfiesExpression",
]);

/**
 * The `const` initialiser an identifier refers to (same file), when it can hold class strings.
 * @param {RuleContext} context
 * @param {Node} identifier
 * @returns {Node | undefined}
 */
function resolveConst(context, identifier) {
  if (identifier.type !== "Identifier") return undefined;
  const parent = /** @type {any} */ (identifier).parent;
  // `obj.prop` (non-computed) and object keys are names, not references.
  if (parent?.type === "MemberExpression" && parent.property === identifier && !parent.computed) {
    return undefined;
  }
  let scope = /** @type {import("eslint").Scope.Scope | null} */ (
    context.sourceCode.getScope(identifier)
  );
  while (scope) {
    const variable = scope.set.get(identifier.name);
    if (variable) {
      const def = variable.defs[0];
      const declarator = /** @type {any} */ (def?.node);
      if (
        def?.type === "Variable" &&
        /** @type {any} */ (def.parent)?.kind === "const" &&
        declarator?.id?.type === "Identifier" &&
        declarator.init
      ) {
        const init = /** @type {Node} */ (declarator.init);
        const isHelperCall =
          init.type === "CallExpression" &&
          init.callee.type === "Identifier" &&
          classHelpers.has(init.callee.name);
        if (resolvableInit.has(init.type) || isHelperCall) return init;
      }
      return undefined;
    }
    scope = scope.upper;
  }
  return undefined;
}

/**
 * Collects the string literals and template chunks below `root` (following same-file constants).
 * @param {RuleContext} context
 * @param {Node} root
 * @returns {Array<{ node: Node; value: string }>}
 */
function collectStrings(context, root) {
  /** @type {Array<{ node: Node; value: string }>} */
  const found = [];
  /** @type {Set<Node>} */
  const followed = new Set();
  /** @param {Node} node */
  const visit = (node) => {
    if (node.type === "Identifier") {
      const init = resolveConst(context, node);
      if (init && !followed.has(init)) {
        followed.add(init);
        visit(init);
      }
      return;
    }
    if (node.type === "Literal" && typeof node.value === "string") {
      found.push({ node, value: node.value });
      return;
    }
    // Comparison operands are values, not classes: `cn(v === "text-white" && "x")` (review N-7).
    if (node.type === "BinaryExpression" && comparisonOperators.has(node.operator)) return;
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
 * @returns {Array<{ raw: string; utility: string; variants: string[] }>}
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
      const variants = lastColon > 0 ? utility.slice(0, lastColon).split(":") : [];
      utility = utility.slice(lastColon + 1);
      utility = utility.replace(/^!/, "").replace(/!$/, "").replace(/^-/, "");
      return { raw, utility, variants };
    });
}

/**
 * Calls `check(node, value)` for every string inside a class context of the file.
 * @param {RuleContext} context
 * @param {(node: Node, value: string) => void} check
 * @returns {Record<string, (node: any) => void>}
 */
export function onClassStrings(context, check) {
  // A string can sit in two contexts at once (`className={cn("…")}`): check it once.
  /** @type {WeakSet<Node>} */
  const seen = new WeakSet();
  /** @param {Node | null | undefined} node */
  const inspect = (node) => {
    if (!node) return;
    for (const { node: stringNode, value } of collectStrings(context, node)) {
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
