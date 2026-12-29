# Threat model — M1 vertical slice (Core identity/company/audit, Connect mock, CRM accounts)

- Date: 2026-11-25 — Status: draft for review by `security-reviewer` and the product owner
- Method: data-flow diagram + STRIDE per element; OWASP ASVS used as checklist (target ASVS level 2 for production products).

## 1. Scope and assets
| Asset | Classification | Notes |
|---|---|---|
| CRM account data (company names, contacts' names, emails, phones) | **Personal data** under Moroccan Law 09-08 when it identifies natural persons | M1 uses synthetic data only |
| User credentials (password hashes), session cookies | Secret | |
| Company memberships / roles | Integrity-critical | defines isolation |
| Audit events | Integrity-critical, contains personal data | append-only |
| ERP connection credentials (mock in M1; real later) | Secret | never logged |
| Licence signing private key (M2) | Crown-jewel secret | offline, never in repo/CI |
| Source code, CI secrets, Claude Code session | Confidential | AI tooling is part of the attack surface |

## 2. Data flow and trust boundaries
```
[Browser SPA] --HTTPS, cookie+antiforgery--> |TB1| [CRM Host: API + static SPA]
[CRM Host] --TLS, runtime DB role--> |TB2| [PostgreSQL: core, crm, connect schemas]
[CRM Host → Connect runtime] --adapter call--> |TB3| [Mock ERP (M1) / Sage sandbox (later)]
[Developer + Claude Code agents] --> |TB4| [Repo, CI, local DB, Docker]
```
Note (2026-12-29): the TLS arrow to PostgreSQL is a **deployment requirement**. The code does not enforce it for a remote database (SEC-G2-3, backlog).

## 3. STRIDE analysis

| # | Element / boundary | Threat | Mitigation (M1 unless noted) | Verified by |
|---|---|---|---|---|
| S1 | TB1 login | Credential stuffing / brute force | Identity lockout, rate limiting per IP+account, generic error messages; MFA for admins (M2) | AT-M1-01, security review |
| S2 | TB1 session | Session hijack / fixation | HttpOnly+Secure+SameSite=Strict cookie, regenerate on login, sliding+absolute expiry, logout invalidates (security stamp) | AT-M1-01 |
| T1 | TB1 state change | CSRF | Antiforgery token on all non-GET; SameSite=Strict | AT-M1-09 |
| T2 | API input | SQL injection | EF Core parameterized queries; raw SQL forbidden by Semgrep rule except reviewed migrations | Semgrep, review |
| T3 | SPA output | XSS | React escaping; no `dangerouslySetInnerHTML`; strict CSP on the entry page: `default-src 'none'`, then `'self'` only for scripts, styles, fonts, images and connections; no `unsafe-inline`, `unsafe-eval` or `data:`; `frame-ancestors`, `base-uri` and `form-action` are `'none'`. Every other response allows nothing | Semgrep, `SecurityHeaderTests` |
| I1 | API → DB | **Cross-company data access (IDOR)** | Server-side company context validated against membership; EF global filters; company from context not body; 404 for foreign ids; **RLS mandatory before customer deployment (PP-01)** | AT-M1-05/06, architecture test |
| T8 | API → DB | Cross-company **write** (update/delete of a foreign object, child row pointing to another company's parent, moving a row between companies) | SaveChanges company guard on Added/Modified/Deleted; composite `(company_id, id)` foreign keys; `company_id` immutable (EF guard + DB trigger) | AT-M1-16 |
| E5 | Session | Stale session or permissions after password change, user disabled, membership/role removed | Security stamp validated every request; admin revoke-sessions; permissions loaded per request from DB, not from cookie claims | AT-M1-17 |
| S4 | Data Protection keys | Key loss logs everyone out / key theft allows cookie forgery | Key ring persisted in DB (M1); **encrypted at rest + rotation/backup tested (PP-03)** | AT-M1-21, PP-03 |
| E6 | DB roles | App compromise used to alter schema or erase audit | Separate migrator / app / audit-reader roles; app not owner, INSERT-only on audit; audit trigger blocks UPDATE/DELETE/TRUNCATE; host refuses to run as owner | AT-M1-18 |
| I7 | Audit API | Reading another company's audit trail | Audit API company-scoped + `core.audit.read` per company; audit reads audited | AT-M1-18 |
| T7 | API idempotency | Replaying a key with a different body, or cross-user replay leaking another user's response | Key scoped by principal + company + operation, request fingerprint; mismatch → 422 | AT-M1-20 |
| I2 | Errors/logs | Leaking PII, secrets, stack traces | Problem details without internals; log redaction for credentials, cookies, auth headers; PII minimisation in logs | AT-M1-11 (redaction), review |
| I3 | Enumeration | Account/user existence leak | Same response for unknown user vs bad password; 404 not 403 for foreign objects | AT-M1-01/06 |
| E1 | Authorization | Missing policy on new endpoint | Fallback policy requires permission; architecture test fails build on endpoint without policy | AT-M1-02 |
| E7 | TB1 static web app | Anonymous surface wider than intended: file outside the build, source map, dot file, or an unknown API path that answers HTML | Only GET and HEAD of `/`, `/favicon.svg` and `/assets/{file}`, plus the entry page on client routes. Names are looked up in memory, never on disk; fixed list of file types; no session or database access; `/api` keeps the deny-by-default fallback | AT-M1-02 (exact list of anonymous endpoints), `WebAppTests` |
| T9 | Host → web build folder | Files changed or added after deployment, a link to a file outside the folder, an incomplete build | Folder set by the operator only; read and checked once at start-up, and the same files are served until the next start; links to served entries refuse the start. **Not covered:** someone who can write to the folder before a start controls the web app. In the container image the folder belongs to root and the host account cannot write to it or to the application. For other installations the operator must ensure the same; signed releases come with ADR-0011 | `WebAppStartTests`; image: write attempt as the host account, by hand (T09a2 handover) |
| E2 | Membership | Forged `X-Alias-Company` header | Header only selects among the user's memberships; non-member → 403 + audited | AT-M1-06 |
| R1 | Audit | Repudiation / audit tampering | Append-only table, runtime role without UPDATE/DELETE, denied attempts audited, correlation ids | AT-M1-08 |
| D1 | API | Resource exhaustion | Max page size, request size limits, rate limit on sign-in, timeouts. Sync endpoints have **concurrency limits only** (per host and per company, DEV-SETUP §5) and no rate limit (SEC-4 and SEC-9, before the first real adapter) | integration tests |
| S3/T4 | TB3 Connect | Malicious/compromised ERP data | Treat ERP data as untrusted input: validate + length limits before upsert; no HTML rendering of ERP fields | AT-M1-11, review |
| I4 | TB3 Connect | Credential leakage via job history | Secrets from configuration/secret store; redaction in logs, errors and run records | AT-M1-11 |
| E3 | TB3 Connect (later) | SSRF via configurable endpoint URLs | Allow-list per connection, block private/link-local/metadata ranges unless explicitly configured sandbox, no redirect following | Connect ADR, tests (Jan) |
| T5 | TB3 Connect | Duplicate/replayed or concurrent sync corrupting data; lost records after a crash | Link key `(company_id, connection_id, object_type, external_id)`; one active run per connection/object (lease + partial unique index); watermark advanced only after commit with overlap reads; interrupted-run recovery; field ownership prevents overwriting ALIAS-owned data; durable jobs + DLQ before deployment (PP-05) | AT-M1-11, AT-M1-19 |
| T6 | TB4 supply chain | Malicious/vulnerable dependency | Lockfiles, license + vulnerability gates, Trivy, minimal deps, pinned tool images | CI |
| I5 | TB4 secrets | Secrets committed | gitleaks in CI, Claude `guard-files` hook, `.gitignore`, user-secrets for dev | CI, hook tests |
| E4 | TB4 AI agents | Agent runs destructive/outward commands, or follows injected instructions from external content | Project hooks (deny/ask), no bypass-permissions mode, reviewers without write tools, no production credentials anywhere on the dev box for agents, web content treated as untrusted | hook self-test, settings |
| I6 | TB4 AI agents | Real customer data reaching AI tools | Synthetic data only; no production DB MCP; demo data separate | policy, review |

## 3b. Future interface — product MCP servers (ADR-0012, not in M1)
To be expanded into its own threat model in the MCP design pack before implementation. Known threats and required controls:
| Threat | Control |
|---|---|
| AI client obtains more than the user may see (privilege escalation, cross-company) | MCP tools call the same application services and policies; per-call permission + company checks; automated authorization parity tests vs REST |
| Prompt injection via returned CRM data steering the client into further extraction | data marked untrusted, static tool descriptions, response-size limits, pagination, rate limits, no bulk-export tool |
| Token theft / long-lived access | OAuth 2.1, scoped, short-lived, revocable tokens; admin revoke per client/user |
| Silent data exfiltration | every call audited (incl. denials) with channel `mcp`; anomaly review; module off by default |
| Personal data transferred to an external AI provider (Law 09-08 / CNDP) | gate PP-11: no customer-data access until legal review D-12 and security requirements are met |

## 3c. Future interface — CLI and MCP for every product (ADR-0013 accepted 2026-11-30, D-24/D-25, not in M1)
Pointer only; the full model is part of the CLI/authorization-server design pack. New trust boundaries: **TB5** CLI client (`aliasctl`) → product API (bearer token over HTTPS); **TB6** local operator → infrastructure commands on the product server.
| Threat | Control (ADR-0013) |
|---|---|
| Token theft from disk, shell history or process list | OS credential store only, no plaintext fallback; tokens never in arguments, shell history, config files, logs, traces, error messages or diagnostics; access tokens ≤ 10 min; rotating refresh tokens (≤ 30 days, ≤ 12 h with admin scopes) with reuse detection (PP-14) |
| Leaked personal access token used for long-term access | user-bound only, mandatory expiry (≤ 90 days, ≤ 30 days admin), minimum scopes and explicit company set, hashed at rest, scanner-detectable prefix, immediate user/admin revocation, last-used tracking, non-admin tokens preferred for scripts (PP-14) |
| Token replay against another product or service (confused deputy) | tokens audience-bound to one product deployment; never forwarded to another product, ERP, external service or AI provider; MCP token passthrough prohibited (PP-14) |
| Device-code phishing | verification page shows client, scopes, companies and host; ≤ 10 min codes; tenant can disable device flow |
| CSRF through the new bearer path | antiforgery kept for cookie writes; bearer only from the `Authorization` header; cookie + bearer together rejected |
| CLI as an administrative bypass | CLI calls only the public API; architecture test forbids persistence references in `*.Cli`; parity tests web/CLI/MCP; server-side permission revalidation on every request |
| Bulk exfiltration via scripted paging | rate limits per credential/user/client type; `--all` hard cap; exports need separate permission and are audited |
| Malicious or tampered plugin executable (PATH hijack, replaced binary) | plugins resolved only from administrator-restricted directories (refused if writable by non-admins); signature verified against trusted ALIAS signing keys or a signed release manifest — an adjacent checksum is not accepted as authentication (PP-14) |
| Rogue or unapproved MCP client | administrator pre-registration only, dynamic registration disabled; per-client and per-user approve/restrict/disable/revoke; on-prem LAN/VPN by default, internet exposure only via the reviewed pattern (PP-11, PP-14) |
| Infrastructure command misuse (restore over the wrong deployment, credential leak, data dump) | local only, never exposed through HTTP or MCP; OS privilege + explicit operator authorization; `--confirm <deployment-id>` as accident prevention only; secrets from env/secret store/stdin; no business data in output; encrypted backups; operator + product audit (PP-15, PP-13) |
| Sensitive HR or external-portal data reached through CLI/MCP | no HR MCP before a dedicated legal and security review; HR CLI under field-level and role-based controls; no CLI/MCP tokens for external Portal users in V1 |

## 3d. CRM V1 — quotes, document files and privacy administration (D-42, not in M1)
Draft for review by `security-reviewer` before implementation. Design: docs/design/crm/16-quotes.md and 20-privacy-and-retention.md.
| Threat | Control | Verified by |
|---|---|---|
| Malicious or oversized logo (script in SVG, hidden data, image bomb) | PNG only, strict reader, checksums, size and dimension limits, metadata removed, no pixel decoding on the server, `nosniff`, administrators only; no malware scan (O-18) | AT-M2-624 |
| Script or misleading content through a document template | options and plain text only; mandatory blocks cannot be hidden; title fixed to "quote" | AT-M2-623 |
| An issued quote altered later | snapshots, database trigger, revisions instead of edits | AT-M2-607, 616, 621 |
| Duplicate, skipped or reused number | locked counter in the issue transaction, unique index, counter never lowered | AT-M2-604, 605, 619, 620 |
| Unvalidated VAT values used with a real customer | provisional mark, `live` mode by default, PP-18 | AT-M2-617, 618 |
| Privacy search or export used to collect personal data | separate permissions, administrators only, reads and exports audited, active company only | AT-M2-1004, 1009, 1012 |
| Fraudulent request (someone pretends to be the person) | identity check required before approval; method recorded | AT-M2-1005 |
| Wrong or malicious erasure | approval and execution separated, impact list, optional second person, holds, audit | AT-M2-1005, 1007 |
| Erased data returns through a sync, an import or a restore | sync skips erased customers; journal and start-up check; import limit documented | AT-M2-1016, 1017 |
| Forged or shortened erasure journal | linked checksums, restricted location, dry run and operator confirmation before repeating | AT-M2-1018 |
| Personal data left in technical copies | purge of idempotency records, previews and dead letters (PP-20) | AT-M2-1006, 1019 |

## 4. Moroccan personal data (Law 09-08 / CNDP) — items for legal review (D-12)
- Prior declaration or authorisation to the CNDP for processing performed by ALIAS (as processor for cloud customers, and possibly as controller for its own customer data).
- Transfer of personal data outside Morocco (cloud region choice, sub-processors, Anthropic tooling is **not** given real data) — generally needs CNDP authorisation or an adequacy basis.
- Data-subject rights: access, rectification, opposition → product features: export per person, correction, deletion/anonymisation that also covers audit `changes` content.
- Retention periods per data category; security measures documentation; breach handling. Provisional periods exist since D-42 for development only (docs/compliance/COMPLIANCE-PLAN.md).
- Copies to cover: business tables, audit events, idempotency records (response bodies, 24 h), import previews, Connect dead letters, issued quotes, exported files, logs and backups. Treatment of each: docs/design/crm/20-privacy-and-retention.md §5.
This threat model is engineering input, **not legal advice**.

## 5. Residual risks after M1 → pre-production gates
M1 runs with synthetic data only. Each residual risk below is a mandatory gate before any real customer data or deployment (register: docs/REVIEW-GATES.md §7):
- PP-01 no RLS yet (EF filters + guards + composite FKs only) · PP-02 no admin MFA · PP-03 Data Protection keys not encrypted at rest · PP-04 no upgrade/restore tests · PP-05 no durable jobs/scheduling/DLQ · PP-06 no audit retention/anonymisation · PP-07 no breached-password check · PP-08 legal (Law 09-08/CNDP) and licence review pending (target 31 Jan 2027) · PP-09 AI review is not an independent human audit: independent review + authorized DAST required · licence verification (ADR-0010) not yet implemented.
- **Audit read view is an app-bug guard only (T02 review S-03).** `core.company_audit_events` filters on the session settings `app.company_id` / `app.audit_tenant_events`, which `alias_app` can set to any value (`set_config`). It protects against an application bug that forgets the company filter, not against a compromised runtime role, which can read every company's audit events through the view. Tracked as gate **PP-01**, extended by owner decision D-21 (2026-11-29): audit records company-isolated in the database from a non-spoofable context, with automated negative tests. Database-level enforcement comes with **PP-01** (RLS keyed on a non-spoofable context) or a `SECURITY DEFINER` function that derives the company from such a context; until then the authoritative check is the audit API (membership + `core.audit.read` per company, AT-M1-18).
- **Audit table owner can tamper (T02 review S-04).** `alias_migrator` owns `core.audit_events`, so it can `ALTER TABLE … DISABLE TRIGGER` and then update or delete audit rows, or drop the table: the append-only trigger fires for every role, the owner included, but the owner can disable it. Mitigations in M1: migrator credentials exist only at deploy time and are never configured on the running host; the host refuses to run as the owner (AT-M1-18, T03/T04). Still open: a separate audit-owner role or an event trigger rejecting `DISABLE TRIGGER` on the audit table, tamper detection (e.g. hash chaining or export to write-once storage) and server-side DDL logging (pgaudit) — registered as pre-production gate **PP-12** (audit integrity, owner decision D-21, 2026-11-29).
- **Role password verifiers in server logs (T02 review S-08).** `db provision-roles` sends SCRAM-SHA-256 verifiers (never plaintext passwords) as bind parameters, staged with `set_config`. A verifier is not the password but allows offline guessing, and it can reach server logs or statistics through `log_statement = all` / `mod` with `log_parameter_max_length` (bind values), `pg_stat_statements.track = all` (nested statements of the `DO` block), `auto_explain`, and error `CONTEXT` lines if a statement fails. Keep statement logging, `auto_explain` and `pg_stat_statements` nested tracking off during provisioning, protect and rotate server logs like secrets, and rotate role passwords if logs were exposed. Registered as pre-production gate **PP-13** (secure database provisioning, owner decision D-21, 2026-11-29).
