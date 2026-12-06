// Minimal typing of the Node APIs used by i18n-completeness.mjs, so `pnpm typecheck` checks the script
// (checkJs) without adding @types/node. Keep in sync with the calls the script makes.
declare module "node:fs" {
  interface Dirent {
    readonly name: string;
    isDirectory(): boolean;
  }
  export function readdirSync(path: string, options: { withFileTypes: true }): Dirent[];
  export function readdirSync(path: string): string[];
  export function readFileSync(path: string, encoding: "utf8"): string;
  export function statSync(path: string): { isDirectory(): boolean };
}
declare module "node:path" {
  export function dirname(path: string): string;
  export function join(...paths: string[]): string;
  export function relative(from: string, to: string): string;
  export function resolve(...paths: string[]): string;
}
declare module "node:url" {
  export function fileURLToPath(url: string | URL): string;
}
declare const process: {
  readonly argv: readonly string[];
  exit(code?: number): never;
};
