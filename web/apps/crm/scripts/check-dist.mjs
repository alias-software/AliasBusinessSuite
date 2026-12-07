#!/usr/bin/env node
// @ts-check
/**
 * Fails the CRM build when a dev-only fixture (src/fixtures, fixtures/*.html: the Médina visual fixture, the
 * fake-API dev entry) or the fake API of `@alias/api-client/fixtures` leaks into the production bundle
 * (review SR-2 / L-1, T08). Run by `pnpm build` after `vite build`.
 */
import { readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative } from "node:path";
import { fileURLToPath } from "node:url";

const dist = join(dirname(fileURLToPath(import.meta.url)), "..", "dist");
// Runtime marker set by src/fixtures/main.tsx, fixture-only data (a synthetic company name that appears
// only in src/fixtures/accounts.ts, review R4-L1) and the fixture source paths (source maps). Other fixture
// names are not usable: "Sahara Emballages SA" is also the example in ui/src/components/initials.ts.
// T08: the fake API's response header and its synthetic users' e-mail domain.
const markers = [
  "aliasDevFixture",
  "fixture-preview",
  "src/fixtures/",
  "medina.html",
  "dev.html",
  "Noria Logistique Nord",
  "x-alias-fake-api",
  "demo.alias.example",
];

/** @param {string} dir @returns {string[]} */
function files(dir) {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    return statSync(path).isDirectory() ? files(path) : [path];
  });
}

const problems = [];
const all = files(dist);
// Precondition (review R4-L1): the source-path markers are only visible in source maps; without them the
// scan would pass vacuously.
if (!all.some((file) => file.endsWith(".js.map"))) {
  problems.push(
    "no .js.map in the build output — source maps are needed to scan for fixture sources",
  );
}
for (const file of all) {
  const name = relative(dist, file).replaceAll("\\", "/");
  if (/(^|\/)fixtures?\//.test(name) || /(^|\/)(medina|dev)\.html$/.test(name)) {
    problems.push(`${name}: fixture file in the build output`);
    continue;
  }
  if (!/\.(html|js|css|map)$/.test(name)) continue;
  const text = readFileSync(file, "utf8");
  for (const marker of markers) {
    if (text.includes(marker)) problems.push(`${name}: contains "${marker}"`);
  }
}

if (problems.length > 0) {
  console.error(
    `check-dist: FAIL — dev-only fixture in the production build or the check cannot run:\n  ${problems.join("\n  ")}`,
  );
  process.exit(1);
}
console.log(
  `check-dist: PASS (no fixture code or files in ${relative(process.cwd(), dist) || "dist"})`,
);
