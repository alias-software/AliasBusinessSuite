# ADR-0013: CLI and MCP compatibility for every ALIAS product

- Status: **Proposed (owner review)**
- Date: 2026-11-30
- Deciders: product owner (approval), architect agent (draft)
- Source: owner decision **D-24** (approved 2026-11-29). D-24 statements are requirements; this ADR only decides *how*.
- Extends: ADR-0012 (MCP, accepted in principle — D-19); relies on ADR-0002, 0004, 0005, 0006, 0008, 0009, 0010, 0011
- Not part of M1 (scope locked by D-02). No M1 change.

## Context
D-24 requires every ALIAS product to be usable from a **command-line interface** (CLI) and through **MCP**:
- **CLI for administrators** (installation/configuration, users and permissions, companies, licences, import/export, backup/restore, health/diagnostics, integration management) **and for end users** (approved product features, exposed progressively).
- Unified grammar `alias <product> <resource> <action>`; interactive authentication; secure, scoped, revocable credentials; interactive and non-interactive use; human and JSON output; standard exit codes; pagination and filtering; fr/en/ar; Windows and Linux; PowerShell and Bash; versioned command contracts and help.
- The CLI uses the **same application services, public API, validation, licensing, permissions and company isolation** as the web app. No administrative bypass, no direct database access. Infrastructure commands (installation, provisioning, restoration) are **separately secured and explicitly authorized**.
- MCP: ADR-0012 extended to every product (read-only first, each write separately approved, off by default, optional licensed module, on-prem and cloud, PP-11).
- Coverage: Core, Connect, CRM, GED, Workflow, BI, Service, Maintenance, Portal, HR, WMS. **Alias AI and Alias PB** stay independent (D-11) and are evaluated in May 2027 — no rewrite, no Core dependency, PB fully offline.
- Timing: CLI/MCP never delay core features, pilots or security gates.

Existing facts that constrain the design:
- Each product is its own host and database (ADR-0002/0004); Core and Connect are libraries embedded in each product host.
- Identity is ASP.NET Core Identity with **cookie sessions + antiforgery** inside each product host (ADR-0005). No OAuth token issuer exists yet; ADR-0005 defers "integration API client tokens" to a later ADR and ADR-0012 notes that MCP needs an OAuth authorization server (likely OpenIddict).
- The CRM host already has deploy-time commands `db provision-roles` and `db migrate` (T02) that run with migrator/superuser credentials and never start the web host. These are the first **infrastructure commands**.
- Problem details carry message keys (ADR-0008); i18n resources exist per locale (ADR-0009).

## Options considered

### A. CLI packaging and the unified `alias` command
1. **One monolithic `alias` executable containing every product's commands.** Simple for users; but couples release cadence and versions of all products, ships commands for products the customer has not bought, and breaks independent deployment. Rejected.
2. **Per-product executables only** (`alias-crm`, `alias-ged`). Independent, but no unified grammar. Rejected as sole answer.
3. **Thin `alias` dispatcher + one plugin executable per product** (`alias crm …` runs `alias-crm …`, the model used by git and kubectl). Each plugin is built, versioned, signed and shipped **with its product**; the dispatcher is a small Core component shipped with every product. **Chosen.**
4. Dispatcher loading product plugins in-process (AssemblyLoadContext). Fewer processes, but plugins built against different Core versions conflict in one process, and trimming/signing get harder. Rejected.

Distribution sub-options: .NET global tool (needs the .NET SDK on customer machines — developer convenience only) vs **self-contained single-file executables per OS** (no runtime prerequisite — chosen for customers).

### B. CLI → server path
1. **CLI calls the product's public REST API** (`/api/v1`, ADR-0008) using a client generated from the committed OpenAPI document. **Chosen** — same endpoints, policies, validation, company context, licensing, audit and rate limits as the web app by construction.
2. CLI calls application services in-process with a database connection. Gives the CLI a database credential and a second enforcement path. **Rejected** (D-24: no direct database access, no bypass).

### C. CLI authentication
1. **OAuth 2.x authorization code + PKCE with loopback redirect** (RFC 8252) when a browser is available, **device authorization grant** (RFC 8628) for SSH/headless sessions, **rotating refresh tokens**, plus **personal access tokens (PATs)** for non-interactive automation. **Chosen.**
2. Resource-owner password grant (CLI collects the password). Removed in OAuth 2.1 drafts, incompatible with MFA (PP-02), teaches users to type passwords into scripts. Rejected.
3. Reuse the browser cookie session in the CLI. Requires a cookie jar on disk and antiforgery handling in a non-browser client; weak revocation semantics. Rejected.
4. Tenant-wide API keys not bound to a user. No user-level permissions or attributable audit. Rejected.

Authorization server location: **embedded in each product host** (OpenIddict server + validation; Apache-2.0 per ADR-0005 — **licence and version to verify** at design time; device flow support is stated in the project README, https://github.com/openiddict/openiddict-core) — consistent with ADR-0005 option 1 and ADR-0012. A central identity product (ADR-0005 future) would later replace issuance, not authorization.

### D. CLI parser library
- **System.CommandLine** (MIT; nuget.org checked 2026-11-30 lists **3.0.0** as the latest stable, with a 2.0.x stable line — compatibility with `net10.0`, trimming and the exact version **to verify** at selection and record in DEPENDENCIES.md).
- Spectre.Console.Cli (MIT — **to verify**). Richer terminal rendering, smaller community for completions.
- Recommendation: System.CommandLine (first-party, completions, help generation); final choice in the CLI design pack.

## Decision (proposed)

### 1. Command structure and naming
- Grammar: `alias <product> <resource> <action> [arguments] [options]`, e.g. `alias crm accounts list --page-size 50`, `alias core users disable <id>`, `alias connect sync start <connection-id>`.
- Global commands live in the dispatcher: `alias login | logout | whoami | profile … | version | completion bash|pwsh | help`.
- `<product>` ∈ `core`, `connect`, `crm`, `ged`, `workflow`, `bi`, `service`, `maintenance`, `portal`, `hr`, `wms` (and `ai`, `pb` only if the May 2027 review approves). Resources are plural nouns, actions are verbs (`list`, `get`, `create`, `update`, `disable`, `export`, `import`, `start`, `cancel`).
- **`core` and `connect` target a product deployment** (they are embedded in product hosts): the profile or `--target <profile>` selects which host. When a central identity product exists, `core` targets it.
- **Executable name is an OPEN DECISION (O-1):** `alias` is a POSIX *intrinsic* utility — a shell built-in in Bash, zsh and sh (POSIX.1-2024 `alias`, APPLICATION USAGE: "This utility is required to be intrinsic", https://pubs.opengroup.org/onlinepubs/9799919799/utilities/alias.html). A program named `alias` on `PATH` is never reached from Bash, which defeats the Bash scripting requirement. This ADR writes `alias` in examples; the shipped name must differ (see Open questions).

### 2. Packaging, projects and distribution
| Project (refines D-24 provisional names) | Kind | Shipped with |
|---|---|---|
| `Alias.Core.Cli` | library: profiles, login flows, credential store, HTTP client + problem-details mapping, output/exit codes, i18n, contract manifest, completion | every product CLI |
| `Alias.Cli` | the dispatcher executable (`alias`) + global commands; resolves plugins | every product |
| `Alias.Core.Cli.Commands` → `alias-core` | Core admin commands (users, roles, memberships, companies, sessions, tokens, licence status, audit, settings, health) | every product |
| `Alias.Connect.Cli` → `alias-connect` | connections, sync runs, dead letters, mappings | products embedding Connect |
| `Alias.Crm.Cli` → `alias-crm` (later `Alias.<Product>.Cli`) | product commands | that product |
| `Alias.Core.Mcp`, `Alias.Crm.Mcp`, `Alias.Connect.Mcp` | in-host MCP modules (ADR-0012) | the product host |

- Self-contained single-file executables for **win-x64 and linux-x64** (arm64: open question), included in each product's release artefacts and installers; optional `PATH` registration. Release artefacts are **signed** and come with a checksum manifest (SECURITY.md); a code-signing certificate is a **paid dependency → owner approval**.
- Plugins are resolved **only from the dispatcher's installation directory** (and an admin-configured directory), never from arbitrary `PATH` entries or the current directory; the dispatcher verifies the plugin's release signature/checksum before executing it (mechanism per OS to verify in the design pack).
- Each plugin may also be invoked directly (`alias-crm accounts list`); behaviour is identical.
- Independence: a customer licensed for CRM only receives `alias`, `alias-core`, `alias-connect`, `alias-crm`. Plugin versions follow their product; the dispatcher only depends on the versioned profile/credential-store format (`profileFormat: 1`).
- Architecture tests: `*.Cli` projects reference only `Alias.Core.Cli`, generated API clients and BCL/approved packages — **never** EF Core, Npgsql, `Alias.<Product>` domain/persistence assemblies or host projects.

### 3. Two command classes and their trust boundaries
| | **API commands** (admin and end user) | **Infrastructure (operator) commands** |
|---|---|---|
| Examples | users, roles, companies, licence status/import, import/export, health, diagnostics, connect, CRM features | provision database roles, migrate/upgrade, backup create/verify, restore, Data Protection key rotation/backup, offline config check (`doctor`) |
| Runs where | any workstation/server with HTTPS to the product host | **on the product's server/container**, next to its configuration and secrets |
| Implemented in | `alias-<product>` plugin → public REST API | the **product host executable** (version-locked to its migrations), as today's `db provision-roles` / `db migrate`; the dispatcher forwards `alias <product> infra …` to the locally installed host only |
| Identity | ALIAS user via OAuth token or PAT | **OS operator** (local Administrators/root or a dedicated operators group owning the install directory and secret files) |
| Authorization | user permissions in the active company ∩ token scopes ∩ licence (§5) | OS privilege **plus explicit per-command authorization**: destructive or irreversible commands (restore, re-provisioning with password change, key rotation) require `--confirm <deployment-id>` matching the installed deployment's identity, also in non-interactive mode (no blanket `--yes`); plan/dry-run output first where possible |
| Secrets | OS credential store / env / stdin (§4) | environment, secret store or stdin only — **never command arguments**; PP-13 logging hygiene for provisioning |
| Audit | product audit trail, `channel=cli` | local append-only operator log (ACL-protected) **and** a product audit record with actor `operator:<os-user>@<host>`, `channel=operator` when the database is reachable (mechanism compatible with PP-12) |
| Data exposure | same as API, rate-limited, exports need export permission | **no command prints business data or credentials**; backups are encrypted with an operator-supplied key/certificate to a configured destination; no plaintext dump to stdout; restore checks product, version compatibility, deployment id and integrity; per-product restore (PP-04) |
| Remote access | yes (HTTPS) | **none**: no HTTP endpoint exists for infrastructure commands. Cloud runs them through the deployment pipeline under the production-access approval rule (CLAUDE.md); Claude agents never run them against production |

- Licence state never blocks infrastructure commands needed to preserve data access: install, migrate, backup, restore, licence import and export work in grace/restricted state (COMMERCIAL.md: no destructive enforcement).

### 4. Authentication and credentials
- **No password or MFA code ever passes through the CLI.** Login opens the product's own sign-in page (loopback + PKCE, default) or shows a device code (`--device`); lockout, rate limits and admin MFA (PP-02) apply unchanged.
- **Device flow hardening** (device-code phishing): the verification page shows client name, requested scopes, company set and server host; user codes expire ≤ 10 min; polling honours `interval`/`slow_down`; tenant admins can disable device flow.
- **Client registration:** `alias-cli` is a public client (no secret); grants: authorization code + PKCE (S256), device code, refresh token. No implicit, no password grant. Loopback redirect `http://127.0.0.1:<ephemeral port>` only.
- **Access tokens:** short-lived (proposed ≤ 10 min), audience = the product host, bound to user, deployment (tenant), **allowed company set** chosen at consent, and scopes. Validated against the server-side token store on each request so revocation is immediate (reference tokens or equivalent — design pack), plus the ADR-0005 security-stamp check: password change, user disabled, memberships removed or admin "revoke sessions" invalidate every CLI/MCP token on the next request.
- **Refresh tokens:** rotating, reuse detection revokes the whole token family (audited); absolute lifetime proposed 30 days, **12 h when admin scopes are granted** (aligned with the web absolute session) — values are O-4.
- **Personal access tokens** (non-interactive automation): created in the web UI or via `alias core tokens create` after an interactive login; opaque, ≥ 256 bits of randomness, recognisable prefix (e.g. `alias_pat_`) so secret scanners (gitleaks custom rule) detect leaks; stored server-side **as a hash only**, shown once; **mandatory expiry** (proposed max 90 days), scopes and company set; last-used timestamp; revocable by the user and by tenant admins; listed per user. Tenant policy can disable PATs. Admin-scoped PATs require MFA re-authentication at creation (PP-02) and a shorter maximum (proposed 30 days). PATs are never usable for infrastructure commands.
- **Scopes are ceilings, not grants:** coarse per product (`<product>.read`, `<product>.write`, `core.admin`, `mcp`). **Effective rights = user permissions in the active company ∩ token scopes ∩ token company set ∩ licensed modules.** Scopes never add a permission the user lacks.
- **Company selection:** `--company <code|id>` or the profile default → `X-Alias-Company` header, validated per request against current memberships **and** the token's company set (ADR-0004); foreign objects → 404.
- **Client-side storage:** OS credential store only — Windows Credential Manager (DPAPI, per user) and Linux Secret Service (libsecret). **No plaintext fallback.** Where no credential store exists (headless Linux, CI, Windows services), the caller supplies a PAT through `ALIAS_TOKEN` or `--token-stdin` from its own secret manager. Tokens are **never** accepted as a command-line argument (process lists, shell history), never written to profile/config files, never logged (HTTP traces redact `Authorization`). Library choice (own P/Invoke + libsecret vs an MIT helper package) **to verify** in the design pack.
- **Transport:** HTTPS only (plain HTTP allowed for `localhost` development); certificate validation always on; on-prem internal CAs via a `--ca-bundle`/profile setting; **no `--insecure` flag**.
- **Profiles** (`%APPDATA%\ALIAS\cli\profiles.json`, `$XDG_CONFIG_HOME/alias/profiles.json`): server URL per product, default company, language, output format — no secrets.
- **Service accounts** (non-human users for unattended integrations): **O-3** — PATs of a named user cover V1; dedicated service principals have licensing (named-user count) and audit implications.

### 5. Browser vs non-browser clients: CSRF and authentication schemes
- The API accepts **two schemes**, selected by a policy scheme: `Authorization: Bearer` → token scheme only; otherwise → cookie scheme (ADR-0005, unchanged).
- **Antiforgery stays mandatory for every cookie-authenticated state-changing request.** It is skipped **only** when the principal was authenticated by the bearer scheme (a browser never attaches a bearer token on its own, so bearer requests are not CSRF-able). A request carrying **both** an auth cookie and a bearer token is rejected (`400`, code `auth.ambiguous_credentials`).
- Bearer tokens are accepted only from the `Authorization` header — never from query strings or cookies. CORS stays closed.
- The OAuth browser pages (authorize/consent, device verification) are cookie-session pages and require antiforgery on their POSTs.

### 6. Output, errors and exit codes
- **stdout** = result; **stderr** = progress, warnings, errors in human mode. No colours, spinners or prompts when stdout/stdin is not a TTY or with `--no-input`; a command that would need a prompt then fails with exit code 2.
- `--output human` (default) | `json` | `ndjson` (streamed list pages). The format never switches implicitly.
- **JSON envelope** (contract): `{ "schemaVersion": "alias.cli.v1", "command": "crm accounts list", "data": …, "page": { "page", "size", "total", "next" }, "warnings": [ … ] }`. `data` is **the API DTO unchanged** (OpenAPI schema), so CLI, REST and MCP shapes match. Errors: `{ "schemaVersion", "command", "error": { "code", "status", "messageKey", "message", "traceId", "errors": [ { "path", "code", "messageKey" } ] } }`.
- **JSON keys are English camelCase and never translated**; values keep ADR-0008 conventions (ISO-8601 UTC, money object, invariant numbers). `message` is localized convenience text and **not** a contract; scripts use `code`.
- **Stable error codes:** problem details gain a `code` extension (dotted, e.g. `crm.account.not_found`, `auth.token_expired`, `licence.module_not_entitled`, `validation.failed`) — an **additive change to ADR-0008**, accepted with this ADR.
- **Exit codes** (identical on Windows and Linux; part of the contract):

| Code | Meaning | Typical source |
|---|---|---|
| 0 | success | 2xx |
| 1 | unexpected error (bug, unhandled) | — |
| 2 | usage error (unknown command/option, missing argument, prompt needed in non-interactive mode) | client-side |
| 3 | authentication required, expired or revoked | 401 |
| 4 | permission denied (incl. scope or company not allowed) | 403 |
| 5 | not found (incl. other company's object) | 404 |
| 6 | validation failed | 400 / 422 |
| 7 | conflict (concurrency, idempotency key in flight or reused, run already active) | 409 / 422 `idempotency-key-reused` |
| 8 | rate limited (after bounded retries) | 429 |
| 9 | licence: product or module not entitled, or restricted state | 403 with a `licence.*` code |
| 10 | server unavailable, timeout, network or TLS error | 5xx / transport |
| 11 | partial success (import/batch with rejected rows — details in output) | job result with rejected items |
| 12 | incompatible CLI/server contract version | client-side check |
| 130 | interrupted (Ctrl+C / SIGINT) | — |

- BSD `sysexits.h` (64–78) was considered; rejected because the codes do not cover auth/licence/rate-limit distinctions scripts need.
- **i18n:** human output, help and error messages in fr (default), en, ar from i18n keys; precedence `--lang` > `ALIAS_LANG` > profile > OS UI culture > `fr`. Arabic human output is supported with a documented limitation: terminal bidirectional rendering varies (Windows Terminal, conhost, Linux terminals); JSON is unaffected. The i18n completeness gate covers CLI resources; whether the CLI reuses `web/packages/i18n` resource files is a design-pack choice.
- **Pagination/filtering:** `--page`, `--page-size` (server max 100, ADR-0008), typed filter options mirroring API query parameters (no free-form query language), `--all` streams pages with a hard cap (`--max-items`, default proposed 10 000) under rate limits. Large extracts use the product's **export** operation (separate permission, audited), not paging. Exports neutralise spreadsheet formula injection in CSV.
- **Writes:** the CLI sends an `Idempotency-Key` on every create/start (ADR-0008) and retries only safe or idempotent requests (max 3, honouring `Retry-After`). Destructive API actions prompt interactively and need `--yes` non-interactively.

### 7. Command contract versioning and help
- Each plugin exports a **command contract manifest** (`alias-<product> contract export`): commands, arguments, options and types, defaults, required permission, read/write classification, exit codes, output schema references (OpenAPI), help-text keys. Committed as `contracts/cli/<product>.v1.json`; **CI fails on drift** (same rule as OpenAPI, ADR-0008).
- Semantic versioning per product CLI, released with the product. Compatible (minor): new commands, options, output fields, error codes. Breaking: removing/renaming commands, options or JSON fields, changing option meaning or exit codes → new contract major; the previous one stays available with deprecation warnings on stderr for at least two minor releases or six months, whichever is longer (O-6). JSON consumers must ignore unknown fields.
- Compatibility check: the CLI reads the product's version metadata (authenticated `GET /api/v1/meta`: product, version, API and contract versions, enabled modules) and exits 12 on an unsupported major. Support window proposed: CLI N works with server N and N−1 minor.
- Help (`--help`, `alias help <product> …`) and a per-release Markdown command reference are generated from the manifest in fr/en/ar. Shell completion for Bash and PowerShell.

### 8. One operation model for REST, CLI and MCP
- Each business capability is an **operation** declared once next to its application service: name (`crm.accounts.search`), required permission, kind (`read` | `write` | `admin`), input/output DTOs, audit action, idempotency requirement, **MCP exposure flag (default off)**. Infrastructure commands are not operations.
- REST endpoints use the operation name as OpenAPI `operationId`; **CLI commands map to REST operations** (§B); **MCP tools are in-host adapters over the same application services and authorization policies** (ADR-0012) — never over raw repositories.
- MCP write tools require an entry in an owner-approved allow-list (changed only by an owner-approved PR); an architecture test fails if a `write`/`admin` operation is MCP-exposed without it. `admin` operations are not MCP-exposed in V1.
- **MCP extension to all products (D-24):** `Alias.Core.Mcp` is the shared foundation; each product adds `Alias.<Product>.Mcp` in its own host; Connect tools (`Alias.Connect.Mcp`) are registered by hosts that embed Connect. MCP clients authenticate against the **same embedded authorization server** as the CLI (OAuth 2.1 per the MCP authorization specification); MCP clients are registered by a tenant admin (dynamic registration off by default — O-7). The `mcp` scope and the per-product `mcp` licence module are both required; module off by default. Served on-prem (customer network) and in cloud. Every ADR-0012 control (audit incl. denials, rate/size limits, pagination, untrusted-data handling, no SQL/shell/code execution, independent security review, **PP-11 per product**) applies to each product's MCP module.

### 9. Licensing
- All enforcement is **server-side**; CLI binaries contain no licence logic (clients are untrusted). Standard CLI use follows the user's product licence and permissions; no separate CLI entitlement.
- Not-entitled product/module → `licence.module_not_entitled` → exit 9. Restricted licence state keeps read and export (ADR-0010).
- MCP = optional `mcp` module per product (ADR-0010). Future "advanced automation" modules (e.g. scheduled CLI jobs, bulk APIs) need separate owner approval (O-8).

### 10. Rate limiting
- ASP.NET Core built-in rate limiter (framework). Partitions: per credential (token/PAT id), per user, per client type (`cli`, `mcp`, `web`), plus tighter limits on token, device-authorization and device-polling endpoints, PAT creation, exports and imports. `429` with `Retry-After`; denials logged; limits configurable per deployment with safe defaults.

### 11. Audit (extends ADR-0006)
- Every audit event gains: **`channel`** (`web` | `cli` | `mcp` | `api` | `system` | `operator`), **`client_id`** (OAuth client, e.g. `alias-cli` or a registered MCP client), **`credential_id`** (token family or PAT id — never the token), **`client_version`** (informational). `channel` and `client_id` are **derived server-side from the credential**, never from a client-supplied header.
- Additionally audited: token issuance and refresh-reuse detection, device-code approvals, PAT create/revoke/expire, admin revocations, MCP enable/disable per client and user, every MCP call and denial (ADR-0012), every infrastructure command (§3).
- Schema change lands with the first CLI/MCP implementation task (own migration, own branch), not in M1.

## Consequences
- **Positive:** one enforcement path (REST + application services) for web, CLI and MCP; products stay independently built, versioned, licensed and shipped; customers script ALIAS in PowerShell/Bash with stable JSON and exit codes; MCP and CLI share the auth server and operation model, so each new product gets both cheaply.
- **Negative / cost:** an OAuth authorization server per product host (new security-critical component, independent review); token store and revocation UI; contract manifests and CI drift checks per product; signed multi-OS artefacts; Arabic terminal rendering is imperfect.
- **Follow-ups:** CLI + auth design pack (operation registry location, token format, credential-store library, parser library, i18n resource reuse) before implementation; threat-model extension (CLI §3c added to the M1 threat model as a pointer; full model in the design pack); ADR-0005's "integration API client tokens" is answered for user-delegated tokens by this ADR (service accounts remain O-3); ADR-0008 gains the `code` extension; ADR-0006 gains the audit fields; existing `db provision-roles`/`db migrate` become the first `infra` commands (naming alignment only, behaviour unchanged).
- **Timing (D-24/D-19):** December 2026 this ADR; after M1, Core + CRM **admin** CLI (login, profiles, users/roles/companies, tokens, licence status, health, connect sync) as bounded tasks that never preempt CRM V1 features or gates; end-user CRM commands alongside approved CRM V1 features; first read-only CRM MCP in February 2027 if capacity allows (D-19), else right after CRM V1; later products in their own milestones; AI/PB evaluated May 2027. If capacity is short, CLI/MCP work slips first.

## Verification
- **Contract:** manifest drift check in CI; golden-file tests of JSON output (success, list page, each error class) per command; exit-code mapping test for every problem `code` and HTTP status; JSON key set identical across `--lang fr|en|ar`.
- **Authorization (integration tests against the real host + PostgreSQL, Testcontainers):** unauthenticated → 3; expired, revoked, refresh-reused and disabled-user tokens → 3 on the next request; missing scope or permission → 4; foreign company id → 5; forged `X-Alias-Company` or company outside the token set → 4 and audited; module not entitled → 9; MCP disabled by default.
- **Parity:** generated from the permissions matrix — for each operation, web (cookie), CLI (bearer) and MCP produce the same allow/deny decision per role and company.
- **CSRF:** cookie-authenticated write without antiforgery → refused; bearer write without antiforgery → accepted; cookie + bearer together → 400; bearer in query string → 401.
- **Credentials:** no token in profile files, logs, process arguments or HTTP traces (automated scan in tests); PAT stored hashed; PAT expiry enforced; admin PAT creation requires MFA re-auth (once PP-02 exists).
- **Infrastructure:** refuses without OS privilege; destructive command refuses without matching `--confirm <deployment-id>` (also non-interactive); secrets never read from arguments; outputs contain no secrets or business rows; audit/operator-log entries written; restore refuses a backup from another product, deployment or incompatible version.
- **Cross-platform:** CI matrix Windows + Linux runs CLI end-to-end scripts in PowerShell and Bash (JSON parsed with `ConvertFrom-Json` / `jq`), plus completion scripts.
- **Architecture tests:** `*.Cli` never references persistence/host assemblies; every endpoint and MCP tool maps to a registered operation with a permission; no MCP-exposed write/admin operation outside the approved allow-list.
- Pre-production gates **PP-14** and **PP-15** (proposed, REVIEW-GATES §7) and **PP-11** per product.

## Open questions (owner)
- **O-1 Executable name.** `alias` is a POSIX shell built-in (Bash/zsh/sh), so `alias crm …` cannot work from Bash. Options: (a) `aliasctl`; (b) `alias-cli`; (c) a short brand token (e.g. `als`); (d) keep `alias` on Windows only (inconsistent docs and scripts). **Recommendation: (a) `aliasctl`, keeping the grammar `aliasctl <product> <resource> <action>` identical on both OSes.** Decides: product owner.
- **O-2 Platforms.** win-x64 + linux-x64 for V1; add linux-arm64 / win-arm64 / macOS? Recommendation: x64 only until a customer asks. Decides: product owner.
- **O-3 Service accounts** for unattended integrations (licensing as named users?). Recommendation: user-bound PATs in V1; revisit with Connect/Workflow needs. Decides: product owner (commercial) + architect.
- **O-4 Token lifetimes:** access ≤ 10 min, refresh 30 days (12 h with admin scopes), PAT max 90 days (30 days admin). Decides: product owner, after security review.
- **O-5 Code-signing certificate** (paid) for Windows executables and the signature scheme for Linux artefacts. Recommendation: buy before the first customer CLI release. Decides: product owner (paid dependency).
- **O-6 Deprecation window** for breaking CLI contract changes (proposed ≥ 2 minor releases or 6 months).
- **O-7 MCP client registration:** admin pre-registration only vs dynamic client registration. Recommendation: pre-registration only in V1. Decides: product owner.
- **O-8 Future "advanced automation" modules** — which capabilities would be licensed separately (D-24 §6). Decides: product owner, later.
- **O-9 On-prem MCP reachability:** cloud-hosted assistants need the customer's MCP endpoint reachable from the internet; exposing it is a customer decision. Should ALIAS document only LAN/VPN-reachable deployments for on-prem V1? Recommendation: yes, internet exposure only with a documented reverse-proxy pattern and PP-11 satisfied. Decides: product owner.
- **O-10 Portal external users and HR:** should external portal users or HR records ever be reachable through CLI/MCP? Recommendation: admin CLI only for Portal; no HR MCP until a specific legal review of sensitive data. Decides: product owner with legal review (D-12).

**Architecture change: requires the product owner's explicit approval before any implementation.**
