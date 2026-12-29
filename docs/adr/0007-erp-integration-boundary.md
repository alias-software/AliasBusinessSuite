# ADR-0007: ERP integration boundary (Alias Connect)

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01, with corrections incorporated below)
- Date: 2026-11-25
- Amendment note, 2026-12-29: §"Contracts and adapters" is amended by [ADR-0014](0014-connect-adapter-composition.md) (D-30). Adapters are named `Alias.Connect.Adapters.<Name>`, and the product host is the composition root.
- Tags: **[M1]** implemented and tested in M1 (mock adapter) · **[PP-xx]** pre-production gate

## Context
CONNECT.md: REST/SOAP adapters, read-only SQL, mapping, schedules, job history, retries, mock adapter; Sage X3/100 first, Intacct discovery. ARCHITECTURE.md: supported interfaces only, read-only first, no writes to Sage business tables, no mandatory Sage dependency, durable jobs, bounded retries, idempotency, DLQ.

ERP targets confirmed by the product owner (D-05, partially open): **Sage X3 V12** (SOAP — already tested by the owner — REST where available, read-only SQL Server); **Sage 100 Comptabilité and Gestion Commerciale** (Objets Métiers SDK, read-only SQL Server); **Sage Intacct** later and must not delay the others. Exact patch versions, API/SDK licensing and sandbox access are confirmed before real connector development (January 2027). Never production credentials; no writes to ERP business tables.

## Decision

### Contracts and adapters
- `Alias.Connect.Abstractions` defines read-only source contracts per business object, starting with `IErpCustomerSource` (page through records changed since a watermark). No write interface exists until an approved ADR adds one.
- Adapters are separate assemblies (`Alias.Connect.Mock` in M1; later `SageX3.Soap`, `SageX3.Rest`, `SageX3.Sql`, `Sage100.ObjetsMetiers`, `Sage100.Sql`, `Intacct`) selected per **connection profile**; version-specific behaviour lives in the adapter. Products reference only the abstractions and the runtime.

### Connections — [M1]
- `connect.connections` (company-owned): id, company_id, adapter type, adapter version profile, display name, non-secret settings, **secret reference** (never the secret), enabled flag.

### Idempotency — [M1]
- External link table, unique on **`(company_id, connection_id, object_type, external_id)`** → ALIAS object id (composite FKs per ADR-0004). Two connections to the same ERP (e.g. test and prod dossiers) never collide; re-running a sync updates or skips, never duplicates.

### Concurrency protection — [M1]
- At most one active run per `(connection_id, object_type)`: partial unique index on `sync_runs (connection_id, object_type) WHERE status = 'running'` plus a run **lease** (`lease_expires_at`, renewed while working). A second start returns 409 with the active run id.

### Safe watermark advancement — [M1]
- Watermark stored per `(connection_id, object_type)` in `connect.sync_watermarks`.
- Records are processed in pages ordered by (change timestamp, external id). The watermark advances **only after a page's upserts and link rows are committed**, in the same transaction as those upserts, and only to the highest change marker fully processed.
- Next run reads from `>= watermark` (overlap), relying on idempotent upsert, so no record is lost when several records share a timestamp. Failed records go to dead letters and do not block the watermark only if recorded durably.

### Field ownership — [M1]
- Each mapped field has an owner: **ERP-owned** (sync may overwrite) or **ALIAS-owned** (sync never overwrites). Accounts created manually in CRM are never overwritten by sync unless explicitly linked. M1: mapping and ownership defined in the mock connection profile (synthetic). Real Sage mappings come from documentation, sandbox inspection and product-owner validation — never guessed.
- When a sync would change an ERP-owned field that a user edited locally since the last sync, the ERP value wins and the change is audited (`system:connect`) with before/after; conflict policies beyond that are a later ADR.

### Interrupted-run recovery — [M1]
- A run whose lease expires (process crash, timeout) is marked `interrupted` by the next start or a sweep; the new run resumes from the last committed watermark. Partially processed pages are safe because upserts are idempotent and the watermark was not advanced.

### Run records, resilience and security — [M1]
- Sync run: status (`running|succeeded|failed|partial|interrupted`), counters, started/finished UTC, error summary with credentials redacted. Poison records → dead-letter rows with reason.
- Timeout on every call; bounded retries (3, exponential backoff + jitter) for transient errors only.
- Credentials via secret store; never logged. Outbound endpoint allow-list per connection, TLS except explicit local sandbox, SSRF defences (no redirects to non-allow-listed hosts, block link-local/metadata ranges).
- **Data ownership:** CRM owns accounts; Connect owns connections, links, runs, watermarks, dead letters. Connect upserts accounts through a CRM application interface that audits as `system:connect`.

### Durable jobs and scheduling — [PP-05]
- M1 runs a sync on request with a persisted run record and lease. Scheduled, durable background execution with a dead-letter queue (job-runner ADR, January) is mandatory before customer deployment.

## Verification
- AT-M1-11 (double run no duplicates, timeout recovery, persistent failure, redaction) — now keyed by connection.
- **AT-M1-19** (new): concurrent start → 409; watermark not advanced when a page fails; records sharing a timestamp across a page boundary are not lost; ALIAS-owned field not overwritten; killed run → `interrupted` and the next run completes without duplicates; two connections with the same external id produce two separate links.
- Architecture test: CRM does not reference adapters.
