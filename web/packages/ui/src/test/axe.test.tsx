import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { expectNoSeriousA11yViolations } from "./axe";

describe("axe helper", () => {
  it("fails on a serious violation (self-test: the helper really runs axe)", async () => {
    render(<button type="button" />);
    await expect(expectNoSeriousA11yViolations()).rejects.toThrow(/button-name/);
  });

  it("passes accessible markup", async () => {
    render(<button type="button">OK</button>);
    await expectNoSeriousA11yViolations();
  });
});
