// @ts-check
import { RuleTester } from "eslint";
import { describe, expect, it } from "vitest";
import { classTokens } from "./class-contexts.js";
import designTokens, { tokenViolation } from "./rules/design-tokens.js";
import logicalProperties, { physicalReplacement } from "./rules/logical-properties.js";
import noLiteralUiText from "./rules/no-literal-ui-text.js";

RuleTester.describe = describe;
RuleTester.it = it;
RuleTester.itOnly = it.only;

const tester = new RuleTester({
  languageOptions: {
    ecmaVersion: 2023,
    sourceType: "module",
    parserOptions: { ecmaFeatures: { jsx: true } },
  },
});

describe("classTokens", () => {
  it("strips variants, the important flag and the negative prefix", () => {
    expect(classTokens("md:hover:!-ml-2  rtl:rotate-180 [margin-left:2px]")).toEqual([
      { raw: "md:hover:!-ml-2", utility: "ml-2", variants: ["md", "hover"] },
      { raw: "rtl:rotate-180", utility: "rotate-180", variants: ["rtl"] },
      { raw: "[margin-left:2px]", utility: "[margin-left:2px]", variants: [] },
    ]);
  });
});

describe("physicalReplacement", () => {
  it.each([
    ["ml-2", "ms-"],
    ["mr-auto", "me-"],
    ["pl-4", "ps-"],
    ["pr-0.5", "pe-"],
    ["scroll-ml-2", "scroll-ms-"],
    ["left-0", "start-"],
    ["right-4", "end-"],
    ["text-left", "text-start"],
    ["text-right", "text-end"],
    ["float-left", "float-start"],
    ["border-l", "border-s"],
    ["border-r-2", "border-e-"],
    ["rounded-l-md", "rounded-s-"],
    ["rounded-tr", "rounded-se"],
    ["rounded-bl-lg", "rounded-es-"],
  ])("%s -> %s", (utility, replacement) => {
    expect(physicalReplacement(utility)).toBe(replacement);
  });

  it.each([
    "ms-2",
    "pe-4",
    "start-0",
    "end-4",
    "text-start",
    "border-s",
    "rounded-se-md",
    "mx-2",
    "px-4",
    "inset-x-0",
    "text-lg",
    "border",
    "rounded-lg",
    "pt-2",
    "mb-4",
  ])("allows %s", (utility) => {
    expect(physicalReplacement(utility)).toBeUndefined();
  });

  it("flags physical arbitrary properties", () => {
    expect(physicalReplacement("[margin-left:2px]")).toBeDefined();
    expect(physicalReplacement("[left:0]")).toBeDefined();
    expect(physicalReplacement("origin-top-left")).toBeDefined();
  });
});

describe("tokenViolation", () => {
  it.each([
    ["bg-red-500", "palette"],
    ["text-white", "palette"],
    ["border-x-gray-200", "palette"],
    ["bg-sky-500/50", "palette"],
    ["bg-[#0369a1]", "color"],
    ["text-[rgb(0_0_0)]", "color"],
    ["[color:oklch(0.5_0.1_200)]", "color"],
    ["p-[13px]", "length"],
    ["w-[12.5rem]", "length"],
  ])("%s -> %s", (utility, violation) => {
    expect(tokenViolation(utility)).toBe(violation);
  });

  it.each([
    "bg-surface",
    "text-fg-muted",
    "bg-action",
    "border-border-input",
    "h-(--alias-control-height-md)",
    "w-[min(100%,var(--alias-dialog-width))]",
    "text-sm",
    "shadow-overlay",
    "ring-2",
  ])("allows %s", (utility) => {
    expect(tokenViolation(utility)).toBeUndefined();
  });
});

tester.run("logical-properties", logicalProperties, {
  valid: [
    'const a = <div className="ms-2 pe-4 text-start border-s rounded-se" />;',
    'const a = <div className={cn("ms-2", active && "start-0")} />;',
    // Not a class context: plain strings may contain the words.
    'const side = "left"; const label = "ml-2";',
    "const a = <div style={{ marginInlineStart: 4, textAlign: 'start' }} />;",
    'const buttonVariants = cva("inline-flex", { variants: { left: { yes: "ps-2" } } });',
  ],
  invalid: [
    {
      code: 'const a = <div className="ml-2 text-left" />;',
      errors: [{ messageId: "physicalClass" }, { messageId: "physicalClass" }],
    },
    {
      code: "const a = <div className={`md:pl-4 ${x}`} />;",
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const a = <div className={cn("flex", open ? "right-0" : "left-0")} />;',
      errors: [{ messageId: "physicalClass" }, { messageId: "physicalClass" }],
    },
    {
      code: 'const v = cva("flex", { variants: { side: { start: "border-l" } } });',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: 'const iconClassName = "mr-2";',
      errors: [{ messageId: "physicalClass" }],
    },
    {
      code: "const a = <div style={{ marginLeft: 4, textAlign: 'right' }} />;",
      errors: [{ messageId: "physicalStyle" }, { messageId: "physicalTextAlign" }],
    },
  ],
});

tester.run("design-tokens", designTokens, {
  valid: [
    'const a = <div className="bg-surface text-fg h-(--alias-control-height-md)" />;',
    "const a = <div style={{ color: 'var(--alias-color-fg)' }} />;",
  ],
  invalid: [
    {
      code: 'const a = <div className="bg-red-500 p-[13px] text-[#fff]" />;',
      errors: [{ messageId: "palette" }, { messageId: "length" }, { messageId: "color" }],
    },
    {
      code: "const a = <div style={{ color: '#ff0000' }} />;",
      errors: [{ messageId: "styleColor" }],
    },
  ],
});

tester.run("no-literal-ui-text", noLiteralUiText, {
  valid: [
    "const a = <p>{t('title')}</p>;",
    "const a = <p> · {count} </p>;",
    'const a = <span aria-label={t("close")} />;',
    {
      code: "const a = <span>ALIAS</span>;",
      options: [{ allow: ["ALIAS"] }],
    },
  ],
  invalid: [
    { code: "const a = <p>Bonjour</p>;", errors: [{ messageId: "literal" }] },
    { code: 'const a = <button aria-label="Fermer" />;', errors: [{ messageId: "literal" }] },
    { code: "const a = <input placeholder={'Nom'} />;", errors: [{ messageId: "literal" }] },
    { code: "const a = <p>مرحبا</p>;", errors: [{ messageId: "literal" }] },
  ],
});
