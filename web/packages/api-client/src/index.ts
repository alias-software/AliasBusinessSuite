/**
 * Placeholder for the client generated from the host's OpenAPI document (ADR-0008, M1 day 5).
 * Until then it only owns the versioned base path and refuses to address another origin.
 */
export const apiBasePath = "/api/v1";

/** Builds a same-origin, versioned API path such as `/api/v1/accounts`. */
export function apiPath(path: string): string {
  if (!path.startsWith("/") || path.startsWith("//") || path.includes("\\")) {
    throw new Error(`API paths must be relative to ${apiBasePath} and start with a single '/'.`);
  }
  return `${apiBasePath}${path}`;
}
