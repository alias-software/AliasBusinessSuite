# ADR-0008: API contracts, errors and data conventions

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01, with corrections incorporated below)
- Date: 2026-11-25
- Amendment note, 2026-12-29 (fact only, decision unchanged): the OpenAPI document is generated and compared with `openapi/crm.v1.json` in a test, not at build time. The TypeScript client is written by hand; generation is postponed to M2 (D-32).

## Decision
- **OpenAPI first-class**: the host generates its OpenAPI document at build time; it is committed (`openapi/<product>.v1.json`) and CI fails on drift. The TypeScript client in `web/packages/api-client` is generated from it.
- Paths versioned `/api/v1/...`. Breaking changes require `/v2` or an ADR.
- Errors: RFC 9457 problem details; validation errors carry field paths and **message keys** for localisation; no stack traces or SQL in responses.
- Lists: page/size pagination with server-enforced max page size 100; no unbounded lists.
- **Idempotency — [M1]**
  - `Idempotency-Key` header accepted on create endpoints and on sync start.
  - A stored idempotency record is scoped by **(principal id, company id, operation name, key)** and stores a **request fingerprint** = SHA-256 of the canonicalised request (method, route template, route values, canonical JSON body).
  - Same scope + same key + same fingerprint → the original status and body are replayed; no second write.
  - Same scope + same key + **different fingerprint** → `422 Unprocessable Content` with problem type `idempotency-key-reused`; nothing is written.
  - A key used by another principal, company or operation is a different record (no cross-user replay or leak).
  - Concurrent duplicate in flight → `409` with `Retry-After`.
  - Records expire after 24 h; stored in the product DB, company-owned.
- Conventions: ids UUIDv7; timestamps ISO-8601 UTC (`timestamptz`); money `{ amount: decimal string, currency: ISO 4217 }` stored as `numeric(19,4)` + `char(3)`; country ISO 3166-1 alpha-2.
- Concurrency: optimistic concurrency token on updates (from the first update endpoint).

## Verification
- Contract-drift CI check; problem-details and pagination tests.
- AT-M1-10 and **AT-M1-20** (new): replay returns the same response; same key with a different body → 422 and no write; same key by another user or company → independent; concurrent duplicates → one write.
