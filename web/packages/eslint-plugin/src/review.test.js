// @ts-check
// Review round 1 (T07a): constants followed by the class rules (M-1), directional utilities (M-1/F10),
// `_` in arbitrary values (L-1), wider literal-text detection (L-2) and the real config wiring (L-4).
import { ESLint, RuleTester } from "eslint";
import tseslint from "typescript-eslint";
import { describe, expect, it } from "vitest";
import { tokenViolation } from "./rules/design-tokens.js";
import logicalProperties, { unpairedDirectional } from "./rules/logical-properties.js";
import noLiteralUiText from "./rules/no-literal-ui-text.js";

RuleTester.describe = describe;
RuleTester.it = it;
RuleTester.itOnly = it.only;

const jsx = {
  languageOptions: {
    ecmaVersion: 2023,
    sourceType: "module",
    parserOptions: { ecmaFeatures: { jsx: true } },
  },
};
const tester = new RuleTester(jsx);
const tsTester = new RuleTester({
  languageOptions: { parser: tseslint.parser, parserOptions: { ecmaFeatures: { jsx: true } } },
});

describe("unpairedDirectional", () => {
  it.each([
    "translate-x-full",
    "translate-x-1/2",
    "translate-x-0.5",
    "translate-x-px",
    "bg-linear-to-r",
    "bg-gradient-to-tl",
  ])("flags %s unless it has an ltr:/rtl: variant", (utility) => {
    expect(unpairedDirectional(utility, [])).toBe(true);
    expect(unpairedDirectional(utility, ["md"])).toBe(true);
    expect(unpairedDirectional(utility, ["rtl"])).toBe(false);
    expect(unpairedDirectional(utility, ["ltr", "md"])).toBe(false);
  });

  it.each(["translate-y-1", "bg-linear-to-b", "scale-x-100", "translate-x-0"])(
    "allows %s",
    (utility) => {
      expect(unpairedDirectional(utility, [])).toBe(false);
    },
  );
});

describe("tokenViolation treats _ as a space (L-1)", () => {
  it.each(["max-h-[calc(100dvh_-_2rem)]", "w-[min(100%,_24px)]"])("flags %s", (utility) => {
    expect(tokenViolation(utility)).toBe("length");
  });

  it("allows a token inside calc()", () => {
    expect(
      tokenViolation("max-h-[calc(100dvh_-_var(--alias-overlay-viewport-gap))]"),
    ).toBeUndefined();
  });
});

tester.run("logical-properties: same-file constants (M-1)", logicalProperties, {
  valid: [
    // Parameters, destructured values and non-class calls are not followed.
    "function f(side) { return <div className={cn(side)} />; }",
    "const { left } = props; const a = <div className={cn(left)} />;",
    'const label = getLabel("ml-2"); const a = <div className={cn(label)} />;',
    'const a = <div className="ltr:translate-x-full rtl:-translate-x-full" />;',
    // No horizontal movement: translate-x-0 (also the negative form) is direction-neutral (review R2-3).
    'const a = <div className="translate-x-0 -translate-x-0 data-[state=open]:translate-x-0" />;',
    'let mutable = "ml-2"; const a = <div className={cn(mutable)} />;',
    // Comparison operands are not class strings (review N-7).
    'const a = <div className={cn(v === "text-left" && "ps-2", side !== "right-0" ? "ms-1" : "me-1")} />;',
  ],
  invalid: [
    {
      code: 'const base = "flex ml-2"; const a = <div className={cn(base, "p-2")} />;',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const sizes = { sm: "pl-2", md: "ps-4" }; const a = <div className={cn(sizes[size])} />;',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const edge = "right-0"; const a = <div className={edge} />;',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const inner = cn("text-left"); const outer = cn(inner); const a = <p className={outer} />;',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const a = <div className={cn(v === "x" && "pl-2")} />;',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const a = <div className="translate-x-full bg-linear-to-r" />;',
      errors: [{ messageId: "directional" }, { messageId: "directional" }],
    },
  ],
});

tsTester.run("logical-properties: TypeScript constants (M-1)", logicalProperties, {
  valid: [],
  invalid: [
    {
      code: 'const variants = { a: "mr-1" } as const; export const x = cn(variants.a);',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const v: Record<string, string> = { a: "border-l" }; export const x = cn(v["a"]);',
      errors: [{ messageId: "physicalClass" }],
    },
  ],
});

tester.run("no-literal-ui-text: expressions and component props (L-2)", noLiteralUiText, {
  valid: [
    "const a = <p>{`${t('a')} — `}</p>;",
    'const a = <p>{" "}</p>;',
    'const a = <Button variant="secondary" side="start" />;',
    "const a = <EmptyState title={t('empty')} />;",
  ],
  invalid: [
    { code: 'const a = <p>{"Bonjour"}</p>;', errors: [{ messageId: "literal" }] },
    { code: "const a = <p>{`Bonjour`}</p>;", errors: [{ messageId: "literal" }] },
    {
      code: 'const a = <p>{ok ? "Oui" : "Non"}</p>;',
      errors: [{ messageId: "literal" }, { messageId: "literal" }],
    },
    { code: 'const a = <p>{ok && "Terminé"}</p>;', errors: [{ messageId: "literal" }] },
    {
      code: 'const a = <EmptyState title="Aucun client" description={"Rien"} />;',
      errors: [{ messageId: "literal" }, { messageId: "literal" }],
    },
    {
      code: 'const a = <Field label={ok ? "Nom" : "Prénom"} hint={`Aide`} />;',
      errors: [{ messageId: "literal" }, { messageId: "literal" }, { messageId: "literal" }],
    },
  ],
});

// calculateConfigForFile loads the whole flat config (typescript-eslint, plugins): a cold start can exceed the
// 5 s default under `pnpm -r test` load (QA-T08-01).
describe("eslint.config.js wiring (L-4)", { timeout: 30_000 }, () => {
  const root = decodeURIComponent(new URL("../../../../", import.meta.url).pathname).replace(
    /^\/([A-Za-z]:)/,
    "$1",
  );
  const eslint = new ESLint({ cwd: root });

  /**
   * @param {any} config
   * @param {string} name
   */
  const severity = (config, name) => {
    const entry = config.rules?.[name];
    return Array.isArray(entry) ? entry[0] : entry;
  };

  it.each([
    "web/apps/crm/src/App.tsx",
    "web/packages/ui/src/components/Button.tsx",
    "web/packages/ui/brand/Logo.tsx",
    "web/packages/i18n/src/I18nProvider.tsx",
  ])("the three alias rules are errors for %s", async (file) => {
    const config = await eslint.calculateConfigForFile(file);
    expect(severity(config, "alias/logical-properties")).toBe(2);
    expect(severity(config, "alias/design-tokens")).toBe(2);
    expect(severity(config, "alias/no-literal-ui-text")).toBe(2);
  });

  it("tests keep the RTL and token rules; only literal text is allowed", async () => {
    const config = await eslint.calculateConfigForFile(
      "web/packages/ui/src/components/data.test.tsx",
    );
    expect(severity(config, "alias/no-literal-ui-text")).toBe(0);
    expect(severity(config, "alias/logical-properties")).toBe(2);
    expect(severity(config, "alias/design-tokens")).toBe(2);
  });
});
