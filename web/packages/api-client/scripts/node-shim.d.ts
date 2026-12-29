// Minimal typing of the Node APIs used by openapi-types.mjs, so `pnpm typecheck` checks the script (checkJs) without
// adding @types/node (same approach as web/packages/i18n/scripts). Keep in sync with the calls the script makes.
declare module "node:fs" {
  export function readFileSync(path: string, encoding: "utf8"): string;
  export function writeFileSync(path: string, data: string, encoding: "utf8"): void;
}
declare module "node:path" {
  export function dirname(path: string): string;
  export function join(...paths: string[]): string;
  export function resolve(...paths: string[]): string;
}
declare module "node:url" {
  export function fileURLToPath(url: string | URL): string;
}
declare const process: {
  readonly argv: readonly string[];
};
