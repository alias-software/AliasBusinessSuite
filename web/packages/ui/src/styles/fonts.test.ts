import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

// Review S3: the self-hosted fonts are the unmodified upstream files recorded in docs/DEPENDENCIES.md §7.6.
// The base is a variable: Vite rewrites `new URL("literal", import.meta.url)` into a served asset URL.
const here = import.meta.url;
const fontsDir = new URL("../../fonts/", here).href;
const sums = readFileSync(new URL("SHA256SUMS", fontsDir), "utf8")
  .split("\n")
  .filter((line) => line.trim().length > 0)
  .map((line) => {
    const match = /^([0-9a-f]{64}) {2}(\S+)$/.exec(line);
    if (!match?.[1] || !match[2]) throw new Error(`Malformed SHA256SUMS line: ${line}`);
    return { hash: match[1], file: match[2] };
  });

async function sha256(bytes: Uint8Array<ArrayBuffer>): Promise<string> {
  const digest = await crypto.subtle.digest("SHA-256", bytes);
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

describe("self-hosted fonts", () => {
  it("lists the five WOFF2 files referenced by fonts.css", () => {
    const fontsCss = readFileSync(new URL("./fonts.css", here), "utf8");
    const referenced = [...fontsCss.matchAll(/url\("\.\.\/\.\.\/fonts\/([^"]+)"\)/g)].map(
      (m) => m[1],
    );
    expect(sums.map((entry) => entry.file).sort()).toEqual([...referenced].sort());
    expect(sums).toHaveLength(5);
  });

  it.each(sums)("$file matches its recorded SHA-256", async ({ file, hash }) => {
    expect(await sha256(readFileSync(new URL(file, fontsDir)))).toBe(hash);
  });

  it("ships the OFL licence next to each font family", () => {
    for (const family of ["inter", "ibm-plex-sans-arabic"]) {
      expect(readFileSync(new URL(`${family}/LICENSE.txt`, fontsDir), "utf8")).toContain(
        "SIL OPEN FONT LICENSE Version 1.1",
      );
    }
  });
});
