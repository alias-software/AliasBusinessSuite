# M1 · T06a — Alias Connect runtime core and mock adapter (Day 6, pulled forward in parallel to T03)

- Owner agent: `integration` · Reviewers: `security-reviewer` (+ `code-reviewer`, `qa` verification)
- Branch: `m1/06-connect` (worktree `.claude/worktrees/m1-06`, from `main` @ 212da51) · Started 2026-12-06
- Sources: ADR-0007 (all [M1] sections), ADR-0002 (module boundaries), ADR-0004 (company scope), ADR-0006 (audit as `system:connect`), ADR-0008 (idempotency on sync start — HTTP part in T06b), M1 milestone §1.4, §3 (account fields), §5 AT-M1-11/19; T02-handover.md "Follow-up T06" (review F-6)
- Acceptance links: **AT-M1-11** and **AT-M1-19** at runtime/library level with real PostgreSQL. The HTTP endpoints (`POST /connect/sync-runs`, `GET /connect/sync-runs/{id}`, `GET /connect/connections`, `Idempotency-Key`, 409 mapping) are **T06b**, after T03 (auth/policies) merges.

## Scope (in)
1. **Abstractions** (`Alias.Connect.Abstractions`): read-only `IErpCustomerSource` (page through records changed since a watermark, ordered by (change timestamp, external id)); connection profile (adapter type, version profile, non-secret settings, **secret reference**, field mapping with **ownership** ERP-owned / ALIAS-owned); a port for CRM upsert (**defined in Connect.Abstractions, implemented in `Alias.Crm`** — CRM owns accounts, ADR-0007 "Data ownership"); a small audit port for `system:connect` events (implemented later by the T04 audit service — do not edit `Alias.Core.Audit`).
2. **Mock adapter** (`Alias.Connect.Mock`): synthetic fixture customers (clearly fictitious), configurable faults for tests (transient timeout, persistent failure, poison record), a mock credential read from the secret reference (env / user-secrets / test fixture) that must never appear in logs, run records, errors or dead letters.
3. **Runtime** (`Alias.Connect.Runtime`) on `ConnectDbContext` (existing T02 tables only):
   - start a run: lease-protected; at most one running run per `(connection_id, object_type)` (partial unique index + lease); a concurrent start returns a typed "already running" result with the active run id (HTTP 409 in T06b);
   - expired lease → previous run marked `interrupted` by the next start, which resumes from the last committed watermark;
   - pages ordered by (change timestamp, external id); upserts + external links + watermark advance committed in **one transaction per page**; next run reads `>= watermark` (overlap) and relies on idempotent upsert;
   - field ownership: ALIAS-owned fields never overwritten; manual CRM accounts not overwritten unless linked; ERP-owned changes audited with before/after;
   - retries: timeout on every call; 3 attempts with exponential backoff + jitter for transient errors only; persistent failure → run `failed`, no duplicates;
   - poison records → `connect.dead_letters` with reason; write `dead_letters.connection_id` from the **same run** (review F-6);
   - run record: status `running|succeeded|failed|partial|interrupted`, counters, UTC times, redacted error summary.
4. **CRM side** (`Alias.Crm`): implement the upsert port against `CrmDbContext` (company-scoped, `source = erp`, server-managed metadata), auditing through the audit port as `system:connect`. Keep it minimal; the CRM accounts API is T05.
5. **Tests** (real PostgreSQL 18 via the existing Testcontainers fixtures — never mocked or skipped; names carry AT ids): every AT-M1-11 and AT-M1-19 scenario that is testable without HTTP (double run → no duplicates; changed fixture → updated + audited; transient timeout retried; persistent failure → `failed` after 3 attempts; redaction of the mock credential in logs/run record/errors/dead letters; concurrent start → already-running; watermark not advanced when a page fails; shared timestamps across a page boundary not lost; ALIAS-owned field not overwritten; killed run → `interrupted` then next run completes without duplicates; two connections with the same external id → two links). Architecture test: products reference only Connect abstractions/runtime, not the mock adapter internals.
6. Docs: `docs/DEPENDENCIES.md` rows under a "T06" subsection for any new package; handover `docs/milestones/M1-tasks/T06-handover.md` (actual commands and results, deviations, follow-ups for T06b).

## Rules
- Package versions exact, **published on or before 2026-11-22**, licences recorded; no paid dependencies. Prefer the BCL (`System.Threading.RateLimiting`, `Task.Delay`) or `Microsoft.Extensions.Resilience` over new packages.
- **Migrations are owned by T02/`database`.** If a schema change is required, stop and report it.
- Do not edit `src/core/**` (parallel T03/T04), `src/crm/Alias.Crm.Host/**`, `web/**`, `.claude/**`, `scripts/**`.
- No network calls (the mock adapter is in-process); no real ERP, no real credentials; synthetic data only.
- Small conventional commits on `m1/06-connect`, each ending with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; push the branch; do not open a PR or merge.
- Done = `bash scripts/ci.sh` and `pwsh -NoProfile -File scripts/ci.ps1` both PASS (19 gates), with the new PostgreSQL tests counted.

## Out of scope
HTTP endpoints and idempotency records (T06b), scheduling/durable jobs (PP-05), real Sage adapters, outbound HTTP/SSRF defences (no outbound calls in M1 mock; record as a follow-up for the first real adapter).
