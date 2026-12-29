/// <reference types="vite/client" />
// The type generator (scripts/openapi-types.mjs, lead decision 2026-12-29): the committed types belong to the committed
// document, the output is deterministic, and everything the generator does not know is refused.
import { describe, expect, it } from "vitest";
import { generateTypes } from "../scripts/openapi-types.mjs";
import committed from "./generated/crm.v1.ts?raw";

const documents = import.meta.glob<unknown>("../../../../openapi/crm.v1.json", {
  eager: true,
  import: "default",
});

type Json = Record<string, unknown>;

/** A small document with one schema, or with other parts replaced. */
function documentOf(schema: unknown, more: { schemas?: Json; paths?: Json; top?: Json } = {}) {
  return {
    openapi: "3.1.1",
    info: { title: "Test", version: "v1" },
    components: { schemas: { Thing: schema, ...more.schemas } },
    paths: more.paths ?? {},
    ...more.top,
  };
}
const generate = (...args: Parameters<typeof documentOf>) =>
  generateTypes(documentOf(...args), "test.json");
/** A document whose only operation is the given one. */
const withOperation = (operation: Json, path = "/things", method = "get") =>
  generate({}, { paths: { [path]: { [method]: operation } } });
const operation = {
  operationId: "listThings",
  responses: { "204": { description: "No Content" } },
};

describe("the committed types", () => {
  it("are up to date with openapi/crm.v1.json (else: pnpm --filter @alias/api-client generate)", () => {
    const [document] = Object.values(documents);
    expect(document).toBeDefined();
    expect(committed).toBe(generateTypes(document, "openapi/crm.v1.json"));
  });
});

describe("generateTypes", () => {
  it("writes members, optional members, null, lists, dictionaries and references", () => {
    const text = generate(
      {
        type: "object",
        required: ["id", "note", "others"],
        properties: {
          id: { type: "string", format: "uuid" },
          note: { type: ["null", "string"], maxLength: 10 },
          count: { type: "integer", format: "int32", minimum: 0, description: "How many." },
          active: { type: "boolean" },
          tags: { type: "array", items: { type: "string" } },
          marks: { type: "array", items: { type: ["null", "string"] } },
          limits: { type: "object", additionalProperties: { type: "integer" } },
          others: { type: "array", items: { $ref: "#/components/schemas/Other" } },
          other: { oneOf: [{ type: "null" }, { $ref: "#/components/schemas/Other" }] },
          any: {},
          "odd-name": { type: "string", format: "date" },
        },
      },
      { schemas: { Other: { enum: ["b", "a"], description: "Two\nletters */." } } },
    );
    expect(text).toContain(`export interface Thing {
  readonly active?: boolean;
  readonly any?: unknown;
  /** How many. */
  readonly count?: number;
  readonly id: string;
  readonly limits?: Readonly<Record<string, number>>;
  readonly marks?: readonly (string | null)[];
  readonly note: string | null;
  readonly "odd-name"?: string;
  readonly other?: Other | null;
  readonly others: readonly Other[];
  readonly tags?: readonly string[];
}`);
    expect(text).toContain(`/** Two letters * /. */
export type Other =
  | "b"
  | "a";`);
  });

  it("writes the operations with their parameters, body and responses", () => {
    const text = generate(
      {},
      {
        paths: {
          "/things/{id}": {
            put: {
              operationId: "updateThing",
              parameters: [
                { name: "id", in: "path", required: true, schema: { type: "string" } },
                { name: "dry", in: "query", schema: { type: "boolean", default: false } },
                { name: "X-Key", in: "header", required: true, schema: { type: "string" } },
              ],
              requestBody: {
                required: true,
                content: { "application/json": { schema: { $ref: "#/components/schemas/Thing" } } },
              },
              responses: {
                "204": { description: "No Content" },
                "400": {
                  description: "Bad Request",
                  content: { "application/problem+json": { schema: { type: "string" } } },
                },
              },
            },
          },
        },
      },
    );
    expect(text).toContain(`export interface Operations {
  readonly updateThing: {
    readonly method: "PUT";
    readonly path: "/things/{id}";
    readonly pathParameters: {
      readonly id: string;
    };
    readonly query: {
      readonly dry?: boolean;
    };
    readonly headers: {
      readonly "X-Key": string;
    };
    readonly body: Thing;
    readonly responses: {
      readonly 204: undefined;
      readonly 400: string;
    };
  };
}`);
  });

  it("gives the same text whatever the order of the keys", () => {
    const a = generate(
      { type: "object", properties: { a: { type: "string" }, b: { type: "string" } } },
      { schemas: { Other: { type: "string" } } },
    );
    const b = generateTypes(
      {
        paths: {},
        components: {
          schemas: {
            Other: { type: "string" },
            Thing: {
              properties: { b: { type: "string" }, a: { type: "string" } },
              type: "object",
            },
          },
        },
        info: {},
        openapi: "3.1.1",
      },
      "test.json",
    );
    expect(b).toBe(a);
  });
});

describe("generateTypes refuses what it does not know, and names the place", () => {
  const string = { type: "string" };
  it.each<[string, unknown, RegExp]>([
    ["a schema that is no object", true, /Thing: an object is expected/],
    ["an unknown keyword", { allOf: [] }, /Thing: unknown type undefined/],
    ["an unknown keyword beside a type", { ...string, nullable: true }, /keyword "nullable"/],
    ["a keyword of another type", { ...string, minimum: 1 }, /keyword "minimum"/],
    ["an unknown keyword of a boolean", { type: "boolean", format: "x" }, /keyword "format"/],
    ["an unknown type", { type: "number" }, /unknown type "number"/],
    ["an unknown format", { ...string, format: "email" }, /unknown format "email"/],
    ["a format of another type", { type: "integer", format: "uuid" }, /format "uuid" for the type/],
    ["a format that is no text", { ...string, format: 1 }, /format: a text is expected/],
    ["two types without null", { type: ["string", "integer"] }, /combination of types/],
    ["three types", { type: ["null", "string", "integer"] }, /combination of types/],
    ["null twice", { type: ["null", "null"] }, /listed twice/],
    ["an unknown reference", { $ref: "#/components/schemas/Missing" }, /unknown reference/],
    ["a reference elsewhere", { $ref: "other.json#/Thing" }, /unknown reference "other.json/],
    [
      "a keyword beside a reference",
      { $ref: "#/components/schemas/Thing", type: "null" },
      /keyword "type"/,
    ],
    ["a union", { oneOf: [string, { type: "integer" }] }, /"oneOf" is only known/],
    ["a oneOf with three options", { oneOf: [{ type: "null" }, string, string] }, /"oneOf"/],
    ["a oneOf that is no list", { oneOf: string }, /"oneOf" is only known/],
    ["a keyword beside oneOf", { oneOf: [], anyOf: [] }, /keyword "anyOf"/],
    ["an enum of numbers", { enum: [1, 2] }, /enum: a text is expected/],
    ["an enum with null", { enum: ["a", null] }, /enum: a text is expected/],
    ["an enum of another type", { enum: ["1"], type: "integer" }, /only known with texts/],
    ["an empty enum", { enum: [] }, /"enum" is empty/],
    ["an enum with a value twice", { enum: ["a", "a"] }, /listed twice/],
    ["a keyword beside enum", { enum: ["a"], const: "a" }, /keyword "const"/],
    ["a list without items", { type: "array" }, /needs "items"/],
    ["a keyword of a list", { type: "array", items: string, minItems: 1 }, /keyword "minItems"/],
    ["an object without members", { type: "object" }, /needs "properties"/],
    [
      "members and a dictionary",
      { type: "object", properties: {}, additionalProperties: string },
      /keyword "properties"/,
    ],
    ["a closed object", { type: "object", additionalProperties: false }, /an object is expected/],
    [
      "a required member that does not exist",
      { type: "object", properties: {}, required: ["id"] },
      /required member "id"/,
    ],
    [
      "a problem deep inside",
      { type: "object", properties: { a: { type: "array", items: { type: "x" } } } },
      /Thing\/properties\/a\/items: unknown type "x"/,
    ],
    ["a description that is no text", { ...string, description: 1 }, /description: a text/],
  ])("%s", (_label, schema, message) => {
    expect(() => generate(schema)).toThrow(message);
  });

  it.each<[string, () => string, RegExp]>([
    [
      "another OpenAPI version",
      () => generate({}, { top: { openapi: "3.0.3" } }),
      /version "3.0.3"/,
    ],
    [
      "an unknown part of the document",
      () => generate({}, { top: { webhooks: {} } }),
      /"webhooks"/,
    ],
    [
      "an unknown part of the components",
      () => generate({}, { top: { components: { schemas: {}, parameters: {} } } }),
      /components: unknown keyword "parameters"/,
    ],
    ["a schema name", () => generate({}, { schemas: { "a-b": {} } }), /not usable as a type name/],
    [
      "a reserved name",
      () => generate({}, { schemas: { Record: {} } }),
      /not usable as a type name/,
    ],
    ["an unknown method", () => withOperation(operation, "/things", "trace"), /unknown method/],
    ["shared parameters of a path", () => withOperation(operation, "/x", "parameters"), /method/],
    ["no operationId", () => withOperation({ responses: {} }), /operationId: a text/],
    ["an unusable operationId", () => withOperation({ ...operation, operationId: "a b" }), /"a b"/],
    [
      "an operationId twice",
      () => generate({}, { paths: { "/a": { get: operation }, "/b": { get: operation } } }),
      /"listThings" is used twice/,
    ],
    [
      "an unknown keyword of an operation",
      () => withOperation({ ...operation, callbacks: {} }),
      /keyword "callbacks"/,
    ],
    [
      "an unknown place of a parameter",
      () =>
        withOperation({ ...operation, parameters: [{ name: "a", in: "cookie", schema: string }] }),
      /parameters\/a: unknown place of a parameter "cookie"/,
    ],
    [
      "an unknown keyword of a parameter",
      () =>
        withOperation({
          ...operation,
          parameters: [{ name: "a", in: "query", schema: string, style: "form" }],
        }),
      /keyword "style"/,
    ],
    [
      "a parameter twice",
      () => {
        const parameter = { name: "a", in: "query", schema: string };
        return withOperation({ ...operation, parameters: [parameter, parameter] });
      },
      /listed twice/,
    ],
    [
      "a path parameter that is not declared",
      () => withOperation(operation, "/things/{id}"),
      /parameters of the path/,
    ],
    [
      "an optional body",
      () => withOperation({ ...operation, requestBody: { content: {} } }),
      /optional body/,
    ],
    [
      "a body that is no JSON",
      () =>
        withOperation({
          ...operation,
          requestBody: { required: true, content: { "text/csv": { schema: string } } },
        }),
      /unknown content \["text\/csv"\]/,
    ],
    [
      "a default response",
      () => withOperation({ ...operation, responses: { default: { description: "x" } } }),
      /responses\/default: unknown status/,
    ],
    [
      "response headers",
      () => withOperation({ ...operation, responses: { "200": { headers: {} } } }),
      /keyword "headers"/,
    ],
    ["no response", () => withOperation({ ...operation, responses: {} }), /no response/],
  ])("%s", (_label, run, message) => {
    expect(run).toThrow(message);
  });
});
