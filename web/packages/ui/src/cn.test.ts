import { describe, expect, it } from "vitest";
import { cn } from "./cn";

describe("cn", () => {
  it("keeps token colour and size utilities side by side", () => {
    expect(cn("text-sm text-fg", "text-fg-muted")).toBe("text-sm text-fg-muted");
    expect(cn("bg-surface border border-border-input", "bg-action")).toBe(
      "border border-border-input bg-action",
    );
    expect(cn("rounded-control shadow-raised", "rounded-container")).toBe(
      "shadow-raised rounded-container",
    );
  });

  it("lets a later utility override an earlier one", () => {
    expect(cn("h-(--alias-control-height-md) px-3", "px-0")).toBe(
      "h-(--alias-control-height-md) px-0",
    );
  });
});
