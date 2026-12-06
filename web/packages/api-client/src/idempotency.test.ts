import { describe, expect, it } from "vitest";
import { canonicalJson, randomUuid } from "./idempotency";

const v4 = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;

describe("randomUuid", () => {
  it("uses crypto.randomUUID when available", () => {
    expect(randomUuid()).toMatch(v4);
    expect(randomUuid()).not.toBe(randomUuid());
  });

  it("falls back to getRandomValues (version 4, variant 10)", () => {
    const source = {
      getRandomValues: <T extends ArrayBufferView>(array: T) => {
        new Uint8Array(array.buffer).fill(0xff);
        return array;
      },
    };
    expect(randomUuid(source)).toBe("ffffffff-ffff-4fff-bfff-ffffffffffff");
  });

  it("refuses to make a key without a secure random source", () => {
    expect(() => randomUuid({})).toThrow(/secure random/);
  });
});

describe("canonicalJson", () => {
  it("sorts keys at every level", () => {
    expect(canonicalJson({ b: 1, a: { d: [{ y: 1, x: 2 }], c: null } })).toBe(
      '{"a":{"c":null,"d":[{"x":2,"y":1}]},"b":1}',
    );
  });
});
