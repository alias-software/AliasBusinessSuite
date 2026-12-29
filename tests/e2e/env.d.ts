// The only Node.js API of the tests, so the package does not need @types/node (as in web/packages/ui).
declare const process: { readonly env: Readonly<Record<string, string | undefined>> };
