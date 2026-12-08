import axe from "axe-core";
import { expect } from "vitest";

/**
 * Runs axe-core (WCAG 2.0–2.2 A/AA rules) and fails on serious or critical violations. Colour contrast
 * cannot be computed in jsdom: it is checked from the tokens (styles/tokens.test.ts) and in the browser.
 */
export async function expectNoSeriousA11yViolations(
  context: Element = document.body,
): Promise<void> {
  const results = await axe.run(context, {
    runOnly: {
      type: "tag",
      values: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa", "best-practice"],
    },
    rules: {
      "color-contrast": { enabled: false },
      // Experimental in axe-core (off by default); QA's browser run enables it (WCAG 2.5.3, review F1).
      "label-content-name-mismatch": { enabled: true },
    },
    resultTypes: ["violations"],
  });
  const serious = results.violations
    .filter((violation) => violation.impact === "serious" || violation.impact === "critical")
    .map(
      (violation) =>
        `${violation.id} (${String(violation.impact)}): ${violation.nodes.map((n) => n.target.join(" ")).join(", ")}`,
    );
  expect(serious).toEqual([]);
}
