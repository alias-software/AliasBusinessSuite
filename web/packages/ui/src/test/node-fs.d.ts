// Minimal typing of the Node APIs the tests use (reading the token stylesheets as text and the font files
// as bytes), so the UI package does not need @types/node. Tests run in Node (Vitest); production code
// never imports node:fs.
declare module "node:fs" {
  export function readFileSync(path: URL | string, encoding: "utf8"): string;
  export function readFileSync(path: URL | string): Uint8Array<ArrayBuffer>;
}
