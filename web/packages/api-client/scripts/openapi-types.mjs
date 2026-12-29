#!/usr/bin/env node
// @ts-check
/**
 * Writes the TypeScript types of the committed OpenAPI document (lead decision 2026-12-29: our own generator, because
 * openapi-typescript 7.13.0 does not accept TypeScript 6; docs/DEPENDENCIES.md §3).
 *
 * Usage: pnpm --filter @alias/api-client generate
 *   openapi/crm.v1.json → src/generated/crm.v1.ts (committed; src/openapi-types.test.ts fails when it is out of date)
 *
 * It knows only what our documents use. Anything else (a keyword, a format, a combination, a reference) is an error
 * with its place in the document, never a guess: a wrong type would be worse than none. To support something new, add
 * it here together with a test.
 */
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

/** @typedef {Record<string, unknown>} Json */

const schemaPrefix = "#/components/schemas/";
const typeName = /^[A-Z][A-Za-z0-9]*$/;
const operationName = /^[a-z][A-Za-z0-9]*$/;
const memberName = /^[A-Za-z_$][A-Za-z0-9_$]*$/;
const methods = new Set(["get", "post", "put", "patch", "delete"]);
/** Names that would hide a TypeScript built-in, or this file's own export. */
const reservedNames = new Set(["Operations", "Record", "Readonly", "Partial", "Array", "Date"]);

/** Names of the parameter groups in the generated types (`path` is the path itself). */
const groupNames = /** @type {Record<string, string>} */ ({
  path: "pathParameters",
  query: "query",
  header: "headers",
});

/** Formats per type. `number` is left out on purpose: amounts are decimal strings (TD-06). */
const formats = {
  string: new Set(["uuid", "date-time", "date"]),
  integer: new Set(["int32"]),
};
/** Limits that do not change the TypeScript type, per type. */
const limits = {
  string: new Set(["minLength", "maxLength", "pattern", "default"]),
  integer: new Set(["minimum", "maximum", "default"]),
  boolean: new Set(["default"]),
};

/**
 * @param {string} where
 * @param {string} message
 * @returns {never}
 */
function refuse(where, message) {
  throw new Error(`OpenAPI types: ${where}: ${message}`);
}

/**
 * @param {unknown} value
 * @param {string} where
 * @returns {Json}
 */
function object(value, where) {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    refuse(where, "an object is expected");
  }
  return /** @type {Json} */ (value);
}

/**
 * @param {unknown} value
 * @param {string} where
 * @returns {string}
 */
function text(value, where) {
  return typeof value === "string" ? value : refuse(where, "a text is expected");
}

/**
 * @param {unknown} value
 * @param {string} where
 * @returns {string[]}
 */
function texts(value, where) {
  if (!Array.isArray(value)) refuse(where, "a list of texts is expected");
  const list = /** @type {unknown[]} */ (value).map((item) => text(item, where));
  if (new Set(list).size !== list.length) refuse(where, "a value is listed twice");
  return list;
}

/**
 * Refuses every key that is not listed.
 * @param {Json} value
 * @param {readonly string[]} known
 * @param {string} where
 */
function onlyKeys(value, known, where) {
  for (const key of Object.keys(value)) {
    if (!known.includes(key)) refuse(where, `unknown keyword "${key}"`);
  }
}

/**
 * Entries in a fixed order, whatever the order in the document.
 * @param {Json} value
 * @returns {[string, unknown][]}
 */
function sorted(value) {
  return Object.entries(value).sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
}

/** @param {string} name */
const member = (name) => (memberName.test(name) ? name : JSON.stringify(name));

/**
 * A description as a comment line; it can end neither the comment nor the line.
 * @param {unknown} description
 * @param {string} indent
 * @param {string} where
 */
function comment(description, indent, where) {
  if (description === undefined) return "";
  const line = text(description, `${where}/description`)
    .replaceAll("*/", "* /")
    .replace(/\s+/g, " ")
    .trim();
  return line === "" ? "" : `${indent}/** ${line} */\n`;
}

/**
 * @param {unknown} value  a schema
 * @param {string} where  its place, for the error
 * @param {string} indent
 * @param {ReadonlySet<string>} names  schemas of the document
 * @returns {string} a TypeScript type
 */
function typeOf(value, where, indent, names) {
  const schema = object(value, where);

  if ("$ref" in schema) {
    onlyKeys(schema, ["$ref", "description"], where);
    const reference = text(schema["$ref"], `${where}/$ref`);
    const name = reference.startsWith(schemaPrefix) ? reference.slice(schemaPrefix.length) : "";
    if (!names.has(name)) refuse(where, `unknown reference "${reference}"`);
    return name;
  }

  if ("oneOf" in schema) {
    onlyKeys(schema, ["oneOf", "description"], where);
    const options = Array.isArray(schema["oneOf"])
      ? /** @type {unknown[]} */ (schema["oneOf"])
      : [];
    const isNull = options.map((option) => {
      const { type, ...rest } = object(option, `${where}/oneOf`);
      return type === "null" && Object.keys(rest).length === 0;
    });
    if (options.length !== 2 || isNull.filter(Boolean).length !== 1) {
      refuse(where, '"oneOf" is only known as one schema or null');
    }
    const index = isNull.indexOf(false);
    return `${typeOf(options[index], `${where}/oneOf/${String(index)}`, indent, names)} | null`;
  }

  if ("enum" in schema) {
    onlyKeys(schema, ["enum", "type", "description"], where);
    if (schema["type"] !== undefined && schema["type"] !== "string") {
      refuse(where, '"enum" is only known with texts');
    }
    const values = texts(schema["enum"], `${where}/enum`);
    if (values.length === 0) refuse(where, '"enum" is empty');
    return values.map((item) => `\n${indent}  | ${JSON.stringify(item)}`).join("");
  }

  // JsonElement of the host: any JSON value.
  if (Object.keys(schema).length === 0) return "unknown";

  let type = schema["type"];
  let nullable = "";
  if (Array.isArray(type)) {
    const others = texts(type, `${where}/type`).filter((item) => item !== "null");
    if (type.length !== 2 || others.length !== 1) {
      refuse(where, `unknown combination of types ${JSON.stringify(type)}`);
    }
    type = others[0];
    nullable = " | null";
  }

  switch (type) {
    case "string":
    case "integer": {
      onlyKeys(schema, ["type", "format", "description", ...limits[type]], where);
      const format = schema["format"];
      if (format !== undefined && !formats[type].has(text(format, `${where}/format`))) {
        refuse(where, `unknown format "${String(format)}" for the type "${type}"`);
      }
      return (type === "string" ? "string" : "number") + nullable;
    }
    case "boolean":
      onlyKeys(schema, ["type", "description", ...limits.boolean], where);
      return `boolean${nullable}`;
    case "array": {
      onlyKeys(schema, ["type", "items", "description"], where);
      if (!("items" in schema)) refuse(where, 'an array needs "items"');
      const item = typeOf(schema["items"], `${where}/items`, indent, names);
      return `readonly ${/^\w+$/.test(item) ? item : `(${item})`}[]${nullable}`;
    }
    case "object": {
      if ("additionalProperties" in schema) {
        onlyKeys(schema, ["type", "additionalProperties", "description"], where);
        const item = typeOf(
          schema["additionalProperties"],
          `${where}/additionalProperties`,
          indent,
          names,
        );
        return `Readonly<Record<string, ${item}>>${nullable}`;
      }
      onlyKeys(schema, ["type", "properties", "required", "description"], where);
      if (!("properties" in schema)) refuse(where, 'an object needs "properties"');
      return membersOf(schema, where, indent, names) + nullable;
    }
    default:
      return refuse(where, `unknown type ${JSON.stringify(type)}`);
  }
}

/**
 * The members of an object schema, in a fixed order.
 * @param {Json} schema
 * @param {string} where
 * @param {string} indent
 * @param {ReadonlySet<string>} names
 */
function membersOf(schema, where, indent, names) {
  const properties = object(schema["properties"], `${where}/properties`);
  const required = new Set(
    schema["required"] === undefined ? [] : texts(schema["required"], `${where}/required`),
  );
  for (const name of required) {
    if (!Object.hasOwn(properties, name)) {
      refuse(where, `the required member "${name}" is not in "properties"`);
    }
  }
  const inner = `${indent}  `;
  const lines = sorted(properties).map(([name, value]) => {
    const place = `${where}/properties/${name}`;
    const type = typeOf(value, place, inner, names);
    const note = comment(object(value, place)["description"], inner, place);
    return `${note}${inner}readonly ${member(name)}${required.has(name) ? "" : "?"}: ${type};\n`;
  });
  return `{\n${lines.join("")}${indent}}`;
}

/**
 * The type of a body: exactly one JSON media type.
 * @param {unknown} content
 * @param {readonly string[]} mediaTypes
 * @param {string} where
 * @param {ReadonlySet<string>} names
 */
function contentType(content, mediaTypes, where, names) {
  const entries = Object.entries(object(content, where));
  const [entry] = entries;
  if (!entry || entries.length !== 1 || !mediaTypes.includes(entry[0])) {
    refuse(where, `unknown content ${JSON.stringify(entries.map(([type]) => type))}`);
  }
  const media = object(entry[1], where);
  onlyKeys(media, ["schema"], where);
  return typeOf(media["schema"], `${where}/schema`, "    ", names);
}

/**
 * @param {string} path
 * @param {string} method
 * @param {Json} operation
 * @param {ReadonlySet<string>} names
 */
function operationType(path, method, operation, names) {
  const where = `paths/${path}/${method}`;
  onlyKeys(
    operation,
    [
      "operationId",
      "summary",
      "description",
      "parameters",
      "requestBody",
      "responses",
      "security",
      "tags",
    ],
    where,
  );
  const lines = [
    `    readonly method: ${JSON.stringify(method.toUpperCase())};`,
    `    readonly path: ${JSON.stringify(path)};`,
  ];

  /** @type {Record<string, { properties: Json; required: string[] }>} */
  const groups = {
    path: { properties: {}, required: [] },
    query: { properties: {}, required: [] },
    header: { properties: {}, required: [] },
  };
  const parameters = operation["parameters"] ?? [];
  if (!Array.isArray(parameters)) refuse(where, '"parameters" is not a list');
  for (const item of /** @type {unknown[]} */ (parameters)) {
    const parameter = object(item, `${where}/parameters`);
    const name = text(parameter["name"], `${where}/parameters`);
    const place = `${where}/parameters/${name}`;
    onlyKeys(parameter, ["name", "in", "required", "description", "schema"], place);
    const kind = text(parameter["in"], place);
    const group = Object.hasOwn(groups, kind) ? groups[kind] : undefined;
    if (!group) return refuse(place, `unknown place of a parameter "${kind}"`);
    if (Object.hasOwn(group.properties, name)) refuse(place, "the parameter is listed twice");
    group.properties[name] = parameter["schema"];
    if (parameter["required"] === true) group.required.push(name);
  }
  const inPath = [...path.matchAll(/\{([^}]*)\}/g)].map((match) => match[1] ?? "");
  const declared = Object.keys(groups["path"]?.properties ?? {});
  if (inPath.length !== declared.length || inPath.some((name) => !declared.includes(name))) {
    refuse(where, "the parameters of the path are not the declared ones");
  }
  for (const [kind, group] of Object.entries(groups)) {
    if (Object.keys(group.properties).length > 0) {
      lines.push(
        `    readonly ${groupNames[kind] ?? kind}: ${membersOf(group, `${where}/${kind}`, "    ", names)};`,
      );
    }
  }

  if (operation["requestBody"] !== undefined) {
    const body = object(operation["requestBody"], `${where}/requestBody`);
    onlyKeys(body, ["content", "required", "description"], `${where}/requestBody`);
    if (body["required"] !== true) refuse(`${where}/requestBody`, "an optional body is not known");
    lines.push(
      `    readonly body: ${contentType(body["content"], ["application/json"], `${where}/requestBody`, names)};`,
    );
  }

  const responses = sorted(object(operation["responses"], `${where}/responses`)).map(
    ([status, value]) => {
      const place = `${where}/responses/${status}`;
      if (!/^[1-5]\d\d$/.test(status)) refuse(place, "unknown status");
      const response = object(value, place);
      onlyKeys(response, ["description", "content"], place);
      const type =
        response["content"] === undefined
          ? "undefined"
          : contentType(
              response["content"],
              ["application/json", "application/problem+json"],
              place,
              names,
            );
      return `      readonly ${status}: ${type};`;
    },
  );
  if (responses.length === 0) refuse(where, "no response");
  lines.push("    readonly responses: {", ...responses, "    };");
  return lines.join("\n");
}

/**
 * The whole module for an OpenAPI 3.1 document. The same document always gives the same text, whatever the order of
 * its keys (the order of an `enum` is kept).
 * @param {unknown} input
 * @param {string} source  name of the document, for the header
 * @returns {string}
 */
export function generateTypes(input, source) {
  const document = object(input, "document");
  onlyKeys(document, ["openapi", "info", "paths", "components", "tags"], "document");
  if (!/^3\.1\.\d+$/.test(text(document["openapi"], "openapi"))) {
    refuse("openapi", `unknown version "${String(document["openapi"])}"`);
  }
  const components = object(document["components"], "components");
  onlyKeys(components, ["schemas", "securitySchemes"], "components");
  const schemas = object(components["schemas"], "components/schemas");
  const names = new Set(Object.keys(schemas));

  const parts = [
    `// Generated from ${source} by web/packages/api-client/scripts/openapi-types.mjs. Do not edit.\n` +
      "// After a change of the document: pnpm --filter @alias/api-client generate\n",
  ];

  for (const [name, value] of sorted(schemas)) {
    const where = `components/schemas/${name}`;
    if (!typeName.test(name) || reservedNames.has(name)) refuse(where, "not usable as a type name");
    const schema = object(value, where);
    const type = typeOf(schema, where, "", names);
    const isInterface = type.startsWith("{") && type.endsWith("}");
    parts.push(
      comment(schema["description"], "", where) +
        (isInterface
          ? `export interface ${name} ${type}\n`
          : `export type ${name} =${type.startsWith("\n") ? "" : " "}${type};\n`),
    );
  }

  /** @type {Map<string, string>} */
  const operations = new Map();
  for (const [path, value] of sorted(object(document["paths"], "paths"))) {
    for (const [method, item] of sorted(object(value, `paths/${path}`))) {
      const where = `paths/${path}/${method}`;
      if (!methods.has(method)) refuse(where, "unknown method");
      const operation = object(item, where);
      const id = text(operation["operationId"], `${where}/operationId`);
      if (!operationName.test(id)) refuse(where, `"${id}" is not usable as a name`);
      if (operations.has(id)) refuse(where, `the operationId "${id}" is used twice`);
      operations.set(
        id,
        `  readonly ${id}: {\n${operationType(path, method, operation, names)}\n  };\n`,
      );
    }
  }
  const all = [...operations].sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
  parts.push(
    "/** Every operation of the API, by operationId. */\n" +
      `export interface Operations {\n${all.map(([, type]) => type).join("")}}\n`,
  );
  return parts.join("\n");
}

function main() {
  const root = join(dirname(fileURLToPath(import.meta.url)), "..");
  const source = "openapi/crm.v1.json";
  const target = join(root, "src", "generated", "crm.v1.ts");
  const document = JSON.parse(readFileSync(join(root, "..", "..", "..", source), "utf8"));
  writeFileSync(target, generateTypes(document, source), "utf8");
  console.log(`Types written to ${target}`);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
