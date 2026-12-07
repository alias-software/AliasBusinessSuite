// T08-S2: navigate() only accepts same-origin app paths.
import { describe, expect, it } from "vitest";
import { navigate } from "./routes";

describe("navigate", () => {
  it.each([
    "https://example.org/",
    "//example.org/",
    "/\\example.org/",
    "/accounts\\..\\x",
    "accounts",
  ])("rejects %s", (to) => {
    expect(() => {
      navigate(to);
    }).toThrow(/Not an app path/);
  });

  it("accepts an app path", () => {
    navigate("/accounts?search=sahara");
    expect(window.location.pathname + window.location.search).toBe("/accounts?search=sahara");
  });
});
