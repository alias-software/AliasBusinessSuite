import { describe, expect, it } from "vitest";
import { apiBasePath, apiPath } from "./index";

describe("apiPath", () => {
  it("prefixes the versioned base path", () => {
    expect(apiBasePath).toBe("/api/v1");
    expect(apiPath("/accounts")).toBe("/api/v1/accounts");
  });

  it.each(["accounts", "//evil.example/x", "/\\evil.example", "https://evil.example/x"])(
    "rejects %s, which could address another origin",
    (path) => {
      expect(() => apiPath(path)).toThrow();
    },
  );
});
