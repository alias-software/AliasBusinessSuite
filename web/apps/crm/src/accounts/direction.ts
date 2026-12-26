/**
 * Direction of a free-text field: the typed text decides (an Arabic name in the French form). An empty field follows
 * the page: with `dir="auto"` the browser would show its caret and placeholder left-to-right in Arabic too.
 */
export function inputDirection(value: string): { readonly dir?: "auto" } {
  return value === "" ? {} : { dir: "auto" };
}
