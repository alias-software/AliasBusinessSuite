#!/usr/bin/env node
// @ts-check
/**
 * Fails the CRM build when the dev-only visual fixture (src/fixtures, fixtures/medina.html) leaks into the
 * production bundle (review SR-2 / L-1). Run by `pnpm build` after `vite build`.
 */
import { readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative } from "node:path";
import { fileURLToPath } from "node:url";

const dist = join(dirname(fileURLToPath(import.meta.url)), "..", "dist");
// Runtime marker set by src/fixtures/main.tsx, fixture-only data and the fixture source paths (source maps).
const markers = ["aliasDevFixture", "fixture-preview", "src/fixtures/", "medina.html"];

/** @param {string} dir @returns {string[]} */
function files(dir) {
  return readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    return statSync(path).isDirectory() ? files(path) : [path];
  });
}

const problems = [];
for (const file of files(dist)) {
  const name = relative(dist, file).replaceAll("\\", "/");
  if (/(^|\/)fixtures?\//.test(name) || name.endsWith("medina.html")) {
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
    `check-dist: FAIL — dev-only fixture in the production build:\n  ${problems.join("\n  ")}`,
  );
  process.exit(1);
}
console.log(
  `check-dist: PASS (no fixture code or files in ${relative(process.cwd(), dist) || "dist"})`,
);
