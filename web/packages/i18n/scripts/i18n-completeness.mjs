#!/usr/bin/env node
// @ts-check
/**
 * i18n completeness gate (ADR-0009, docs/REVIEW-GATES.md §1): every translation key must exist in fr, en and
 * ar, in every namespace of every package and app.
 *
 * Usage: node web/packages/i18n/scripts/i18n-completeness.mjs [webDir]   (default: the web/ directory)
 * Scans every `locales/<locale>/<namespace>.json` below webDir (node_modules, dist, coverage skipped).
 * Fails (exit 1) on: a missing or extra locale directory, a namespace file missing in a locale, a key missing
 * in a locale, an empty or non-string value, interpolation variables ({{name}}) that differ from French,
 * and plural keys (key_one, key_other …) missing a plural category the locale needs (Intl.PluralRules).
 */
import { readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

export const requiredLocales = ["fr", "en", "ar"];
const referenceLocale = "fr";
const pluralSuffix = /_(zero|one|two|few|many|other)$/;
const skippedDirectories = new Set(["node_modules", "dist", "coverage", ".vite", ".git"]);

/**
 * Flattens a namespace tree into `a.b.c` -> value; reports values that are not non-empty strings.
 * @param {Record<string, unknown>} tree
 * @param {string} prefix
 * @param {Map<string, string>} out
 * @param {string[]} problems
 * @param {string} where
 * @returns {Map<string, string>}
 */
function flatten(tree, prefix, out, problems, where) {
  for (const [key, value] of Object.entries(tree)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (typeof value === "string") {
      if (value.trim() === "") problems.push(`${where}: "${path}" is empty`);
      out.set(path, value);
    } else if (value !== null && typeof value === "object" && !Array.isArray(value)) {
      flatten(/** @type {Record<string, unknown>} */ (value), path, out, problems, where);
    } else {
      problems.push(
        `${where}: "${path}" must be a string or an object, found ${JSON.stringify(value)}`,
      );
    }
  }
  return out;
}

/**
 * @param {string} text
 * @returns {Set<string>}
 */
function variables(text) {
  return new Set([...text.matchAll(/\{\{\s*([\w.]+)[^}]*\}\}/g)].map((m) => m[1] ?? ""));
}

/**
 * @param {Set<string>} a
 * @param {Set<string>} b
 */
function sameSet(a, b) {
  return a.size === b.size && [...a].every((item) => b.has(item));
}

/** @param {Set<string>} set */
function format(set) {
  return [...set].sort().join(", ") || "none";
}

/**
 * Checks one bundle (all namespaces of one package/app).
 * @param {Record<string, Record<string, unknown>>} bundle  `{ fr: { ns: tree }, en: …, ar: … }`
 * @param {string} label  shown in messages (e.g. the locales directory)
 * @returns {{ problems: string[]; keyCount: number; namespaces: string[] }}
 */
export function checkBundle(bundle, label) {
  const problems = [];
  for (const locale of Object.keys(bundle)) {
    if (!requiredLocales.includes(locale)) problems.push(`${label}: unexpected locale "${locale}"`);
  }
  for (const locale of requiredLocales) {
    if (!bundle[locale]) problems.push(`${label}: locale "${locale}" is missing`);
  }
  const namespaces = [...new Set(Object.values(bundle).flatMap((ns) => Object.keys(ns)))].sort();
  let keyCount = 0;

  for (const namespace of namespaces) {
    /** @type {Map<string, Map<string, string>>} */
    const keysByLocale = new Map();
    for (const locale of requiredLocales) {
      const tree = bundle[locale]?.[namespace];
      if (tree === undefined) {
        if (bundle[locale]) problems.push(`${label}: ${locale}/${namespace}.json is missing`);
        continue;
      }
      if (tree === null || typeof tree !== "object" || Array.isArray(tree)) {
        problems.push(`${label}: ${locale}/${namespace}.json must contain a JSON object`);
        continue;
      }
      keysByLocale.set(
        locale,
        flatten(
          /** @type {Record<string, unknown>} */ (tree),
          "",
          new Map(),
          problems,
          `${label} ${locale}/${namespace}`,
        ),
      );
    }

    // Split plain keys and plural groups (base -> forms).
    const plainKeys = new Set();
    const pluralBases = new Set();
    for (const keys of keysByLocale.values()) {
      for (const key of keys.keys()) {
        const match = key.match(pluralSuffix);
        if (match) pluralBases.add(key.slice(0, -match[0].length));
        else plainKeys.add(key);
      }
    }
    keyCount += plainKeys.size + pluralBases.size;

    const reference = keysByLocale.get(referenceLocale);
    for (const key of [...plainKeys].sort()) {
      for (const [locale, keys] of keysByLocale) {
        if (!keys.has(key)) {
          problems.push(`${label}: "${namespace}:${key}" is missing in ${locale}`);
          continue;
        }
        const expected = reference?.get(key);
        if (locale !== referenceLocale && expected !== undefined) {
          const want = variables(expected);
          const have = variables(keys.get(key) ?? "");
          if (!sameSet(want, have)) {
            problems.push(
              `${label}: "${namespace}:${key}" in ${locale} uses {{${format(have)}}}, French uses {{${format(want)}}}`,
            );
          }
        }
      }
    }

    for (const base of [...pluralBases].sort()) {
      let referenceVariables;
      for (const [locale, keys] of keysByLocale) {
        if (plainKeys.has(base) && keys.has(base)) continue; // plain fallback key; plural forms optional
        const categories = new Intl.PluralRules(locale).resolvedOptions().pluralCategories;
        const missing = categories.filter((category) => !keys.has(`${base}_${category}`));
        if (missing.length > 0) {
          problems.push(
            `${label}: plural "${namespace}:${base}" in ${locale} lacks ${missing.map((c) => `_${c}`).join(", ")}`,
          );
        }
        const used = new Set();
        for (const category of categories) {
          const text = keys.get(`${base}_${category}`);
          if (text) for (const name of variables(text)) if (name !== "count") used.add(name);
        }
        if (locale === referenceLocale) referenceVariables = used;
        else if (referenceVariables && !sameSet(used, referenceVariables)) {
          problems.push(
            `${label}: plural "${namespace}:${base}" in ${locale} uses {{${format(used)}}}, French uses {{${format(referenceVariables)}}}`,
          );
        }
      }
    }
  }
  return { problems, keyCount, namespaces };
}

/**
 * Finds every `locales` directory below `root` (skipping build output and dependencies).
 * @param {string} root
 * @returns {string[]}
 */
export function findLocaleDirectories(root) {
  /** @type {string[]} */
  const found = [];
  /** @param {string} dir */
  const walk = (dir) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      if (!entry.isDirectory() || skippedDirectories.has(entry.name)) continue;
      const path = join(dir, entry.name);
      if (entry.name === "locales") found.push(path);
      else walk(path);
    }
  };
  walk(root);
  return found.sort();
}

/**
 * Reads `<dir>/<locale>/<namespace>.json` into a bundle.
 * @param {string} localesDir
 * @returns {Record<string, Record<string, unknown>>}
 */
export function readBundle(localesDir) {
  /** @type {Record<string, Record<string, unknown>>} */
  const bundle = {};
  for (const locale of readdirSync(localesDir)) {
    const localeDir = join(localesDir, locale);
    if (!statSync(localeDir).isDirectory()) continue;
    bundle[locale] = {};
    for (const file of readdirSync(localeDir)) {
      if (!file.endsWith(".json")) continue;
      bundle[locale][file.slice(0, -".json".length)] = JSON.parse(
        readFileSync(join(localeDir, file), "utf8"),
      );
    }
  }
  return bundle;
}

function main() {
  const here = dirname(fileURLToPath(import.meta.url));
  const webDir = resolve(process.argv[2] ?? join(here, "..", "..", ".."));
  const directories = findLocaleDirectories(webDir);
  const problems = [];
  if (directories.length === 0) problems.push(`no locales directory found below ${webDir}`);
  for (const dir of directories) {
    const label = relative(webDir, dir).replaceAll("\\", "/");
    let result;
    try {
      result = checkBundle(readBundle(dir), label);
    } catch (error) {
      problems.push(`${label}: ${error instanceof Error ? error.message : String(error)}`);
      continue;
    }
    problems.push(...result.problems);
    console.log(
      `${label}: ${result.namespaces.length} namespace(s) [${result.namespaces.join(", ")}], ${result.keyCount} key(s) x ${requiredLocales.join("/")}`,
    );
  }
  if (problems.length > 0) {
    console.error(`i18n completeness: FAIL (${problems.length} problem(s))`);
    for (const problem of problems) console.error(`  - ${problem}`);
    process.exit(1);
  }
  console.log(
    `i18n completeness: PASS (${directories.length} bundle(s), locales ${requiredLocales.join(", ")})`,
  );
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
