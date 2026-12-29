import type {
  Account,
  AccountSource,
  AntiforgeryResponse,
  MeResponse,
  MeUser,
  Membership,
  Page,
} from "./contract";

// Runtime checks of 2xx bodies: the UI never renders a body that does not have the contract's shape (it gets an
// `invalid-response` error instead). Every member of the type must be present: `null` only where the document allows it,
// absent never. Extra members are allowed (a newer server).

export type Guard<T> = (value: unknown) => value is T;

/** Made by {@link nullable} only. TypeScript alone would accept a check that refuses `null` for a nullable member. */
interface AllowsNull {
  readonly allowsNull: true;
}

/**
 * One check per member of T: a member that is added, renamed, removed or made nullable (or not) in the document is a
 * type error here.
 */
type Shape<T> = {
  readonly [K in keyof T]-?: null extends T[K] ? Guard<T[K]> & AllowsNull : Guard<T[K]>;
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

/** An object with every member of the shape. */
export function isObjectOf<T extends object>(shape: Shape<T>): Guard<T> {
  const checks = Object.entries<Guard<unknown>>(shape);
  return (value): value is T =>
    isRecord(value) && checks.every(([name, check]) => check(value[name]));
}

export const isString: Guard<string> = (value) => typeof value === "string";

/** For a member that the document allows to be null. */
export function nullable<T>(guard: Guard<T>): Guard<T | null> & AllowsNull {
  const check = (value: unknown): value is T | null => value === null || guard(value);
  return Object.assign(check, { allowsNull: true } as const);
}

export const isCount: Guard<number> = (value): value is number =>
  typeof value === "number" && Number.isInteger(value) && value >= 0;

export function isListOf<T>(guard: Guard<T>): Guard<readonly T[]> {
  return (value): value is readonly T[] => Array.isArray(value) && value.every(guard);
}

/** One of the values of an enum of the document. As a record, so that a new value is a type error. */
export function isOneOf<T extends string>(values: Readonly<Record<T, true>>): Guard<T> {
  return (value): value is T => isString(value) && Object.hasOwn(values, value);
}

export function isPageOf<T>(guard: Guard<T>): Guard<Page<T>> {
  return isObjectOf<Page<T>>({
    items: isListOf(guard),
    page: isCount,
    pageSize: isCount,
    totalCount: isCount,
  });
}

export const isMeResponse = isObjectOf<MeResponse>({
  user: isObjectOf<MeUser>({ id: isString, userName: isString, displayName: isString }),
  memberships: isListOf(
    isObjectOf<Membership>({
      companyId: isString,
      companyName: isString,
      roles: isListOf(isString),
      permissions: isListOf(isString),
    }),
  ),
});

// Header names: RFC 9110 token characters only (the value comes from the server, it is sent back as a header).
const headerNamePattern = /^[A-Za-z0-9!#$%&'*+.^_`|~-]+$/;
const isHeaderName: Guard<string> = (value): value is string =>
  isString(value) && headerNamePattern.test(value);
const isFilledString: Guard<string> = (value): value is string =>
  isString(value) && value.length > 0;

export const isAntiforgeryResponse = isObjectOf<AntiforgeryResponse>({
  headerName: isHeaderName,
  requestToken: isFilledString,
});

export const isAccount = isObjectOf<Account>({
  id: isString,
  name: isString,
  code: nullable(isString),
  ice: nullable(isString),
  email: nullable(isString),
  phone: nullable(isString),
  city: nullable(isString),
  countryCode: isString,
  source: isOneOf<AccountSource>({ manual: true, erp: true }),
  createdAt: isString,
  updatedAt: isString,
});
