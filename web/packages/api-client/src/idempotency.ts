type RandomSource = Partial<Pick<Crypto, "randomUUID" | "getRandomValues">>;

// `randomUUID` is missing outside secure contexts, `crypto` itself in very old runtimes.
function platformCrypto(): RandomSource | undefined {
  return globalThis.crypto;
}

/** Random UUID (v4) for `Idempotency-Key`: `crypto.randomUUID` when available, else `getRandomValues`. */
export function randomUuid(source?: RandomSource): string {
  const random: RandomSource = source ?? platformCrypto() ?? {};
  if (typeof random.randomUUID === "function") return random.randomUUID();
  if (typeof random.getRandomValues !== "function") {
    throw new Error("No secure random source (crypto.getRandomValues) is available.");
  }
  const bytes = random.getRandomValues(new Uint8Array(16));
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40; // version 4
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80; // variant 10
  const hex = Array.from(bytes, (byte) => byte.toString(16).padStart(2, "0")).join("");
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

/** JSON with object keys sorted at every level, so equal bodies give equal text. */
export function canonicalJson(value: unknown): string {
  return JSON.stringify(value, (_key, item: unknown) => {
    if (typeof item !== "object" || item === null || Array.isArray(item)) return item;
    return Object.fromEntries(
      Object.entries(item as Record<string, unknown>).sort(([a], [b]) =>
        a < b ? -1 : a > b ? 1 : 0,
      ),
    );
  });
}

/**
 * One create attempt (ADR-0008 `Idempotency-Key`): the same key is reused while the same body is retried
 * (network failure, timeout, 5xx, 409 in flight), so the server writes at most once; a different body, or
 * a new attempt after `settle()` (success, 422 key reused, key refused by the server, form closed), gets a new key.
 */
export interface IdempotentAttempt {
  /** Key for this body: the pending key if the body is unchanged, otherwise a new one. */
  keyFor(body: unknown): string;
  /** Ends the attempt; the next call to `keyFor` starts a new one. */
  settle(): void;
}

export function createIdempotentAttempt(newKey: () => string = randomUuid): IdempotentAttempt {
  let pending: { readonly fingerprint: string; readonly key: string } | undefined;
  return {
    keyFor(body) {
      const fingerprint = canonicalJson(body);
      if (pending?.fingerprint !== fingerprint) pending = { fingerprint, key: newKey() };
      return pending.key;
    },
    settle() {
      pending = undefined;
    },
  };
}
