// T08-S2: navigate() only accepts same-origin app paths.
import { describe, expect, it } from "vitest";
import { navigate, parseRoute } from "./routes";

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

describe("parseRoute (review M1/S7)", () => {
  it.each([
    ["/", { name: "home" }],
    ["/accounts", { name: "accounts" }],
    ["/accounts/", { name: "accounts" }],
    ["/accounts/new", { name: "account-new" }],
    [
      "/accounts/0190f3a1-0000-7000-8000-000000000001",
      { name: "account", id: "0190f3a1-0000-7000-8000-000000000001" },
    ],
    ["/accounts/%", { name: "not-found" }],
    ["/accounts/%E0%A4%A", { name: "not-found" }],
    ["/accounts/not-an-id", { name: "not-found" }],
    ["/accounts/a/b", { name: "not-found" }],
    ["/other", { name: "not-found" }],
  ] as const)("%s", (pathname, route) => {
    expect(parseRoute(pathname)).toEqual(route);
  });
});
