import type { Account, AntiforgeryResponse, MeResponse, Membership, Page } from "./contract";

// Minimal runtime checks of 2xx bodies: the UI never renders a body that does not have the contract's shape
// (it gets an `invalid-response` error instead). Extra members are allowed.

type Guard<T> = (value: unknown) => value is T;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

const isString = (value: unknown): value is string => typeof value === "string";
const isNullableString = (value: unknown): value is string | null =>
  value === null || typeof value === "string";
const isStringArray = (value: unknown): value is string[] =>
  Array.isArray(value) && value.every(isString);
const isCount = (value: unknown): value is number =>
  typeof value === "number" && Number.isInteger(value) && value >= 0;

function isMembership(value: unknown): value is Membership {
  return (
    isRecord(value) &&
    isString(value["companyId"]) &&
    isString(value["companyName"]) &&
    isStringArray(value["roles"]) &&
    isStringArray(value["permissions"])
  );
}

export const isMeResponse: Guard<MeResponse> = (value): value is MeResponse => {
  if (!isRecord(value)) return false;
  const user = value["user"];
  const memberships = value["memberships"];
  return (
    isRecord(user) &&
    isString(user["id"]) &&
    isString(user["userName"]) &&
    isString(user["displayName"]) &&
    Array.isArray(memberships) &&
    memberships.every(isMembership)
  );
};

// Header names: RFC 9110 token characters only (the value comes from the server, it is sent back as a header).
const headerNamePattern = /^[A-Za-z0-9!#$%&'*+.^_`|~-]+$/;

export const isAntiforgeryResponse: Guard<AntiforgeryResponse> = (
  value,
): value is AntiforgeryResponse =>
  isRecord(value) &&
  isString(value["requestToken"]) &&
  value["requestToken"].length > 0 &&
  (value["headerName"] === undefined ||
    (isString(value["headerName"]) && headerNamePattern.test(value["headerName"])));

export const isAccount: Guard<Account> = (value): value is Account =>
  isRecord(value) &&
  isString(value["id"]) &&
  isString(value["name"]) &&
  isNullableString(value["code"] ?? null) &&
  isNullableString(value["ice"] ?? null) &&
  isNullableString(value["email"] ?? null) &&
  isNullableString(value["phone"] ?? null) &&
  isNullableString(value["city"] ?? null) &&
  isString(value["countryCode"]) &&
  (value["source"] === "manual" || value["source"] === "erp") &&
  isString(value["createdAt"]) &&
  isString(value["updatedAt"]);

export function isPageOf<T>(guard: Guard<T>): Guard<Page<T>> {
  return (value): value is Page<T> =>
    isRecord(value) &&
    Array.isArray(value["items"]) &&
    value["items"].every(guard) &&
    isCount(value["page"]) &&
    isCount(value["pageSize"]) &&
    isCount(value["totalCount"]);
}

/** Fills optional account members the server may omit (`null` when absent). */
export function normaliseAccount(account: Account): Account {
  return {
    ...account,
    code: account.code ?? null,
    ice: account.ice ?? null,
    email: account.email ?? null,
    phone: account.phone ?? null,
    city: account.city ?? null,
  };
}
