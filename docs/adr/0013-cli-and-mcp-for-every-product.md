# ADR-0013: CLI and MCP compatibility for every ALIAS product

- Status: **Accepted (2026-11-30, product owner — Control Room D-25, approved with changes)**
- Date: 2026-11-30 (proposed); accepted 2026-11-30 with the D-25 decisions incorporated
- Deciders: product owner (approval), architect agent (draft)
- Source: owner decision **D-24** (approved 2026-11-29) sets the requirements; owner decision **D-25** (2026-11-30) answers O-1…O-10, adds ten architecture requirements and approves gates PP-14 and PP-15. Both are requirements; this ADR decides *how*.
- Extends: ADR-0012 (MCP, accepted in principle — D-19); relies on ADR-0002, 0004, 0005, 0006, 0008, 0009, 0010, 0011
- Not part of M1 (scope locked by D-02). **No M1 change.** CLI and MCP implementation starts after M1 per D-24 and D-19; the 30 June 2027 commercial launch target is unchanged.

## Context
D-24 requires every ALIAS product to be usable from a **command-line interface** (CLI) and through **MCP**:
- **CLI for administrators** (installation/configuration, users and permissions, companies, licences, import/export, backup/restore, health/diagnostics, integration management) **and for end users** (approved product features, exposed progressively).
- Unified grammar `aliasctl <product> <resource> <action>` (executable name per D-25 O-1; D-24 wrote it as `<cli> <product> <resource> <action>`); interactive authentication; secure, scoped, revocable credentials; interactive and non-interactive use; human and JSON output; standard exit codes; pagination and filtering; fr/en/ar; Windows and Linux; PowerShell and Bash; versioned command contracts and help.
- The CLI uses the **same application services, public API, validation, licensing, permissions and company isolation** as the web app. No administrative bypass, no direct database access. Infrastructure commands (installation, provisioning, restoration) are **separately secured and explicitly authorized**.
- MCP: ADR-0012 extended to every product (read-only first, each write separately approved, off by default, optional licensed module, on-prem and cloud, PP-11).
- Coverage: Core, Connect, CRM, GED, Workflow, BI, Service, Maintenance, Portal, HR, WMS. **Alias AI and Alias PB** stay independent (D-11) and are evaluated in May 2027 — no rewrite, no Core dependency, PB fully offline.
- Timing: CLI/MCP never delay core features, customer pilots or security gates.

Existing facts that constrain the design:
- Each product is its own host and database (ADR-0002/0004); Core and Connect are libraries embedded in each product host.
- Identity is ASP.NET Core Identity with **cookie sessions + antiforgery** inside each product host (ADR-0005). No OAuth token issuer exists yet; ADR-0005 defers "integration API client tokens" to a later ADR and ADR-0012 notes that MCP needs an OAuth authorization server (likely OpenIddict).
- The CRM host already has deploy-time commands `db provision-roles` and `db migrate` (T02) that run with migrator/superuser credentials and never start the web host. These are the first **infrastructure commands**.
- Problem details carry message keys (ADR-0008); i18n resources exist per locale (ADR-0009).
- `alias` cannot be the executable name: it is a POSIX *intrinsic* utility — a shell built-in in Bash, zsh and sh (POSIX.1-2024 `alias`, APPLICATION USAGE: "This utility is required to be intrinsic", https://pubs.opengroup.org/onlinepubs/9799919799/utilities/alias.html). A program named `alias` on `PATH` is never reached from Bash, which would defeat the Bash scripting requirement. Hence `aliasctl` (D-25 O-1).

## Options considered

### A. CLI packaging and the unified `aliasctl` command
1. **One monolithic `aliasctl` executable containing every product's commands.** Simple for users; but couples release cadence and versions of all products, ships commands for products the customer has not bought, and breaks independent deployment. Rejected.
2. **Per-product executables only** (`aliasctl-crm`, `aliasctl-ged`). Independent, but no unified grammar. Rejected as sole answer.
3. **Thin `aliasctl` dispatcher + one plugin executable per product** (`aliasctl crm …` runs `aliasctl-crm …`, the model used by git and kubectl). Each plugin is built, versioned, signed and shipped **with its product**; the dispatcher is a small Core component shipped with every product. **Chosen.**
4. Dispatcher loading product plugins in-process (AssemblyLoadContext). Fewer processes, but plugins built against different Core versions conflict in one process, and trimming/signing get harder. Rejected.

Distribution sub-options: .NET global tool (needs the .NET SDK on customer machines — developer convenience only) vs **self-contained single-file executables per OS** (no runtime prerequisite — chosen for customers).

Executable name options (O-1): (a) `aliasctl`; (b) `alias-cli`; (c) a short brand token (e.g. `als`); (d) keep `alias` on Windows only. **(a) chosen by the owner (D-25).**

### B. CLI → server path
1. **CLI calls the product's public REST API** (`/api/v1`, ADR-0008) using a client generated from the committed OpenAPI document. **Chosen** — same endpoints, policies, validation, company context, licensing, audit and rate limits as the web app by construction.
2. CLI calls application services in-process with a database connection. Gives the CLI a database credential and a second enforcement path. **Rejected** (D-24: no direct database access, no bypass).

### C. CLI authentication
1. **OAuth 2.x authorization code + PKCE with loopback redirect** (RFC 8252) when a browser is available, **device authorization grant** (RFC 8628) for SSH/headless sessions, **rotating refresh tokens**, plus **personal access tokens (PATs)** for non-interactive automation. **Chosen.**
2. Resource-owner password grant (CLI collects the password). Removed in OAuth 2.1 drafts, incompatible with MFA (PP-02), teaches users to type passwords into scripts. Rejected.
3. Reuse the browser cookie session in the CLI. Requires a cookie jar on disk and antiforgery handling in a non-browser client; weak revocation semantics. Rejected.
4. Tenant-wide API keys not bound to a user. No user-level permissions or attributable audit. Rejected (D-25 O-3: no shared accounts or tenant-wide unrestricted API keys).

Authorization server location: **embedded in each product host** (OpenIddict server + validation; Apache-2.0 per ADR-0005 — **licence and version to verify** at design time; device flow support is stated in the project README, https://github.com/openiddict/openiddict-core) — consistent with ADR-0005 option 1 and ADR-0012. A central identity product (ADR-0005 future) would later replace issuance, not authorization.

### D. CLI parser library
- **System.CommandLine** (MIT; nuget.org checked 2026-11-30 lists **3.0.0** as the latest stable, with a 2.0.x stable line — compatibility with `net10.0`, trimming and the exact version **to verify** at selection and record in DEPENDENCIES.md).
- Spectre.Console.Cli (MIT — **to verify**). Richer terminal rendering, smaller community for completions.
- Recommendation: System.CommandLine (first-party, completions, help generation); final choice in the CLI design pack.

## Decision

### 1. Command structure and naming (D-25 O-1)
- Dispatcher executable: **`aliasctl`**. Product plugin executables: **`aliasctl-<product>`** — `aliasctl-core`, `aliasctl-connect`, `aliasctl-crm`, `aliasctl-ged`, `aliasctl-workflow`, `aliasctl-bi`, `aliasctl-service`, `aliasctl-maintenance`, `aliasctl-portal`, `aliasctl-hr`, `aliasctl-wms`. Identical names on Windows (`.exe`) and Linux.
- Grammar: `aliasctl <product> <resource> <action> [arguments] [options]`, e.g. `aliasctl crm accounts list --page-size 50`, `aliasctl core users disable <id>`, `aliasctl connect sync start <connection-id>`.
- Global commands live in the dispatcher: `aliasctl login | logout | whoami | profile … | version | completion bash|pwsh | help`.
- `<product>` ∈ `core`, `connect`, `crm`, `ged`, `workflow`, `bi`, `service`, `maintenance`, `portal`, `hr`, `wms` (and `ai`, `pb` only if the May 2027 review approves). Resources are plural nouns, actions are verbs (`list`, `get`, `create`, `update`, `disable`, `export`, `import`, `start`, `cancel`).
- **`core` and `connect` target a product deployment** (they are embedded in product hosts): the profile or `--target <profile>` selects which host. When a central identity product exists, `core` targets it.
- The **`Alias.*` .NET namespace and project naming convention is kept** (`Alias.Cli`, `Alias.Core.Cli`, `Alias.Crm.Cli`, …); only shipped executable names, the OAuth client id and documentation use `aliasctl`.

### 2. Packaging, projects and distribution
| Project (refines D-24 provisional names) | Kind | Shipped with |
|---|---|---|
| `Alias.Core.Cli` | library: profiles, login flows, credential store, HTTP client + problem-details mapping, output/exit codes, i18n, contract manifest, completion, plugin verification | every product CLI |
| `Alias.Cli` → `aliasctl` | the dispatcher executable + global commands; resolves and verifies plugins | every product |
| `Alias.Core.Cli.Commands` → `aliasctl-core` | Core admin commands (users, roles, memberships, companies, sessions, tokens, licence status, audit, settings, health) | every product |
| `Alias.Connect.Cli` → `aliasctl-connect` | connections, sync runs, dead letters, mappings | products embedding Connect |
| `Alias.Crm.Cli` → `aliasctl-crm` (later `Alias.<Product>.Cli` → `aliasctl-<product>`) | product commands | that product |
| `Alias.Core.Mcp`, `Alias.Crm.Mcp`, `Alias.Connect.Mcp` | in-host MCP modules (ADR-0012) | the product host |

- **Platforms (D-25 O-2):** self-contained single-file executables for **win-x64 and linux-x64** in V1, included in each product's release artefacts and installers; optional `PATH` registration. The design stays **compatible with future ARM64 and macOS builds** (no x64-only native dependencies, no OS assumptions outside the credential-store and ACL abstractions, runtime identifiers parameterised in the build) **without committing to implement them**.
- **Signed release artefacts (D-25 O-5):** required **before the first customer CLI release** — Windows executable signing with trusted timestamping, Linux artefact signatures, a **signed checksum manifest** per release, secure signing-key storage, and documented certificate renewal and revocation procedures. Certificate providers, pricing and a recommendation are **presented to the owner before any purchase; D-25 authorizes no paid purchase**.
- **Plugin resolution and verification (D-25 requirements 1–2):** plugins are resolved **only from the dispatcher's installation directory** and, optionally, one admin-configured plugin directory — never from arbitrary `PATH` entries, the current directory or user-writable locations. Plugin installation directories are **restricted to authorized administrators** (Windows ACL: Administrators/SYSTEM write, users read/execute; Linux: root-owned, not group/world-writable); the dispatcher refuses a plugin directory or file writable by non-administrators. Before executing a plugin, the dispatcher **verifies its signature against trusted ALIAS signing keys** (public keys embedded in the signed dispatcher, with a rotation/revocation list) **or a signed release manifest** listing each plugin's hash. **A checksum stored beside an executable is not authentication** and is never sufficient on its own. Exact per-OS mechanism (Authenticode policy, manifest format, key rotation) to verify in the design pack.
- Each plugin may also be invoked directly (`aliasctl-crm accounts list`); behaviour is identical.
- **Independence (D-25 requirement 7):** a customer licensed for CRM only receives `aliasctl`, `aliasctl-core`, `aliasctl-connect`, `aliasctl-crm`. Plugin versions follow their product; the dispatcher only depends on the versioned profile/credential-store format (`profileFormat: 1`) and the trusted-key set. Each product stays independently deployable and licensable.
- Architecture tests: `*.Cli` projects reference only `Alias.Core.Cli`, generated API clients and BCL/approved packages — **never** EF Core, Npgsql, `Alias.<Product>` domain/persistence assemblies or host projects.

### 3. Two command classes and their trust boundaries
| | **API commands** (admin and end user) | **Infrastructure (operator) commands** |
|---|---|---|
| Examples | users, roles, companies, licence status/import, import/export, health, diagnostics, connect, CRM features | provision database roles, migrate/upgrade, backup create/verify, restore, Data Protection key rotation/backup, offline config check (`doctor`) |
| Runs where | any workstation/server with HTTPS to the product host | **on the product's server/container**, next to its configuration and secrets |
| Implemented in | `aliasctl-<product>` plugin → public REST API | the **product host executable** (version-locked to its migrations), as today's `db provision-roles` / `db migrate`; the dispatcher forwards `aliasctl <product> infra …` to the locally installed host only |
| Identity | ALIAS user via OAuth token or PAT | **OS operator** (local Administrators/root or a dedicated operators group owning the install directory and secret files) |
| Authorization | user permissions in the active company ∩ token scopes ∩ licence (§4) | OS privilege **plus explicit per-command authorization** of the operator (design pack: operators group membership and, for destructive commands, a documented change approval). Destructive or irreversible commands (restore, re-provisioning with password change, key rotation) additionally require `--confirm <deployment-id>` matching the installed deployment's identity, also in non-interactive mode (no blanket `--yes`); plan/dry-run output first where possible. **`--confirm` is an accident-prevention mechanism (wrong server, wrong deployment), not an authorization control** and never substitutes for operator authorization (D-25 requirement 5) |
| Secrets | OS credential store / env / stdin (§4) | environment, secret store or stdin only — **never command arguments**; PP-13 logging hygiene for provisioning |
| Audit | product audit trail, `channel=cli` | local append-only operator log (ACL-protected) **and** a product audit record with actor `operator:<os-user>@<host>`, `channel=operator` when the database is reachable (mechanism compatible with PP-12) |
| Data exposure | same as API, rate-limited, exports need export permission | **no command prints business data or credentials**; backups are encrypted with an operator-supplied key/certificate to a configured destination; no plaintext dump to stdout; restore checks product, version compatibility, deployment id and integrity; per-product restore (PP-04) |
| Remote access | yes (HTTPS) | **none: infrastructure commands are never exposed through HTTP or MCP** (D-25 O-9). No HTTP endpoint and no MCP tool exists for them. Cloud runs them through the deployment pipeline under the production-access approval rule (CLAUDE.md); Claude agents never run them against production |

- Licence state never blocks infrastructure commands needed to preserve data access: install, migrate, backup, restore, licence import and export work in grace/restricted state (COMMERCIAL.md: no destructive enforcement).

### 4. Authentication and credentials
- **Least privilege (D-25 requirement 3):** every CLI and MCP credential carries the minimum scopes and company set needed; scopes default to read; admin scopes are requested explicitly and never granted by default.
- **No password or MFA code ever passes through the CLI.** Login opens the product's own sign-in page (loopback + PKCE, default) or shows a device code (`--device`); lockout, rate limits and admin MFA (PP-02) apply unchanged.
- **Device flow hardening** (device-code phishing): the verification page shows client name, requested scopes, company set and server host; user codes expire ≤ 10 min; polling honours `interval`/`slow_down`; tenant admins can disable device flow.
- **Client registration:** the CLI is the public client `aliasctl` (no secret); grants: authorization code + PKCE (S256), device code, refresh token. No implicit, no password grant. Loopback redirect `http://127.0.0.1:<ephemeral port>` only.
- **Maximum lifetimes (D-25 O-4)** — administrators may configure **shorter** values per tenant/deployment, never longer:

| Credential | Maximum lifetime |
|---|---|
| Access token | 10 minutes |
| Refresh token (standard) | 30 days absolute |
| Refresh token when admin scopes are granted | 12 hours absolute (aligned with the web absolute session) |
| Personal access token (standard) | 90 days |
| Personal access token with admin scopes | 30 days |

- **Access tokens:** bound to user, deployment (tenant), **allowed company set** chosen at consent, and scopes. Validated against the server-side token store on each request so **revocation is immediate** (reference tokens or equivalent — design pack), plus the ADR-0005 security-stamp check: password change, user disabled, memberships removed or admin "revoke sessions" invalidate every CLI/MCP token on the next request. **Permissions are revalidated server-side on every request**; a token never caches rights.
- **Audience binding and no forwarding (D-25 O-4):** every token is **audience-bound to the intended product deployment** (issuer and audience = that product host's deployment identity); a token issued by one deployment is rejected by every other product or deployment. Until a central identity product exists, the CLI holds one credential per product deployment (separate `aliasctl login` per target). **An ALIAS token is never forwarded** to another product, to an ERP, to an external service or to an AI provider; any cross-product or outbound call needs its own separately authorized authentication mechanism (e.g. Connect credentials, ADR-0007). MCP servers do not pass through client tokens (token passthrough is prohibited).
- **Refresh tokens:** rotating; **reuse detection** revokes the whole token family (audited); lifetimes per the table above.
- **Personal access tokens (D-25 O-3)** for unattended automation in V1, **user-bound only**: issued to a **named, identifiable user**; minimum necessary scopes; **explicit company set**; **mandatory expiry** (table above); **immediate revocation** by the user and by tenant admins; **full auditability** (creation, each use via `credential_id`, last-used timestamp, revocation, expiry). Created in the web UI or via `aliasctl core tokens create` after an interactive login; opaque, ≥ 256 bits of randomness, recognisable prefix (e.g. `alias_pat_`) so secret scanners (gitleaks custom rule) detect leaks; stored server-side **as a hash only**, shown once; listed per user. Tenant policy can disable PATs. Admin-scoped PATs require **MFA re-authentication** at creation (PP-02). **Non-administrative PATs are the recommended form for unattended scripts**; documentation and the UI steer to them. **No shared accounts and no tenant-wide unrestricted API keys.** PATs are never usable for infrastructure commands.
- **Service accounts / service principals:** not in V1. Dedicated non-human identities are designed later, particularly for Alias Connect and Alias Workflow (separate ADR: licensing as named users, ownership, audit). **The final commercial architecture must not require customers to use personal administrator accounts for long-running integrations.**
- **Scopes are ceilings, not grants:** coarse per product (`<product>.read`, `<product>.write`, `core.admin`, `mcp`). **Effective rights = user permissions in the active company ∩ token scopes ∩ token company set ∩ licensed modules.** Scopes never add a permission the user lacks.
- **Sensitive operations (D-25 requirement 4):** operations classified `admin` or flagged sensitive in the operation registry (§8) — e.g. permission changes, licence import, PAT creation with admin scopes, bulk export, destructive actions — require explicit authorization: the specific permission, an admin-scoped credential, a recent MFA re-authentication where PP-02 applies, and an interactive confirmation or `--yes` in non-interactive mode. `--yes` is accident prevention, not authorization. The exact list of sensitive operations and their step-up rules are defined in the design pack and the permissions matrix of each product.
- **Company selection:** `--company <code|id>` or the profile default → `X-Alias-Company` header, validated per request against current memberships **and** the token's company set (ADR-0004); foreign objects → 404.
- **Client-side storage:** OS credential store only — Windows Credential Manager (DPAPI, per user) and Linux Secret Service (libsecret). **No plaintext fallback.** Where no credential store exists (headless Linux, CI, Windows services), the caller supplies a PAT through `ALIAS_TOKEN` or `--token-stdin` from its own secret manager. Library choice (own P/Invoke + libsecret vs an MIT helper package) **to verify** in the design pack.
- **No secrets in logs, history, arguments, errors or diagnostics (D-25 requirement 6):** tokens are **never** accepted as a command-line argument (process lists, shell history), never written to profile/config files, never logged (HTTP traces redact `Authorization`, cookies and token-endpoint bodies), never echoed in error messages, problem details or stack traces, and never included in diagnostic bundles (`--verbose`, `doctor`, crash reports), which redact tokens, PAT values, connection strings and secret-bearing environment variables. The same applies server-side (logs, audit `changes`, MCP call audit with redacted arguments).
- **Transport:** HTTPS only (plain HTTP allowed for `localhost` development); certificate validation always on; on-prem internal CAs via a `--ca-bundle`/profile setting; **no `--insecure` flag**.
- **Profiles** (`%APPDATA%\ALIAS\cli\profiles.json`, `$XDG_CONFIG_HOME/alias/profiles.json`): server URL per product, default company, language, output format — no secrets.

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
- **Writes:** the CLI sends an `Idempotency-Key` on every create/start (ADR-0008) and retries only safe or idempotent requests (max 3, honouring `Retry-After`). Destructive API actions prompt interactively and need `--yes` non-interactively (accident prevention; authorization is server-side, §4).

### 7. Command contract versioning, compatibility and help (D-25 O-6)
- Each plugin exports a **command contract manifest** (`aliasctl-<product> contract export`): commands, arguments, options and types, defaults, required permission, read/write classification, exit codes, output schema references (OpenAPI), help-text keys. Committed as `contracts/cli/<product>.v1.json`; **CI fails on drift** (same rule as OpenAPI, ADR-0008).
- Semantic versioning per product CLI, released with the product. Compatible (minor): new commands, options, output fields, error codes. Breaking: removing/renaming commands, options or JSON fields, changing option meaning or exit codes → new contract major. JSON consumers must ignore unknown fields.
- **Deprecation window:** a deprecated command, option or field keeps working for **at least two minor releases or six months, whichever is longer**, with: a **deprecation warning** on stderr (and in the JSON `warnings` array), the **replacement command** named in the warning and help, **migration documentation** in the release notes and command reference, **stable JSON contracts and exit codes** throughout the window, and **automated compatibility tests** (previous contract manifest and golden files run against the new release in CI).
- **Security exception:** a breaking security fix may remove or change a command earlier, only with a documented approval (owner, with the security reviewer's finding) recorded in the release notes and STATUS.md.
- Compatibility check: the CLI reads the product's version metadata (authenticated `GET /api/v1/meta`: product, version, API and contract versions, enabled modules) and exits 12 on an unsupported major. Support window proposed: CLI N works with server N and N−1 minor.
- Help (`--help`, `aliasctl help <product> …`) and a per-release Markdown command reference are generated from the manifest in fr/en/ar. Shell completion for Bash and PowerShell.

### 8. One operation model for REST, CLI and MCP
- Each business capability is an **operation** declared once next to its application service: name (`crm.accounts.search`), required permission, kind (`read` | `write` | `admin`), sensitivity flag, input/output DTOs, audit action, idempotency requirement, **MCP exposure flag (default off)**. Infrastructure commands are not operations and can never be registered as REST endpoints or MCP tools.
- REST endpoints use the operation name as OpenAPI `operationId`; **CLI commands map to REST operations** (§B); **MCP tools are in-host adapters over the same application services and authorization policies** (ADR-0012) — never over raw repositories.
- MCP write tools require an entry in an owner-approved allow-list (changed only by an owner-approved PR); an architecture test fails if a `write`/`admin` operation is MCP-exposed without it. `admin` operations are not MCP-exposed in V1.
- **MCP extension to all products (D-24):** `Alias.Core.Mcp` is the shared foundation; each product adds `Alias.<Product>.Mcp` in its own host; Connect tools (`Alias.Connect.Mcp`) are registered by hosts that embed Connect. MCP clients authenticate against the **same embedded authorization server** as the CLI (OAuth 2.1 per the MCP authorization specification), with the same lifetimes, audience binding and no-forwarding rule (§4). The `mcp` scope and the per-product `mcp` licence module are both required; module off by default. Served on-prem and in cloud. Every ADR-0012 control (audit incl. denials, rate/size limits, pagination, untrusted-data handling, no SQL/shell/code execution, independent security review, **PP-11 per product**) applies to each product's MCP module.
- **MCP client registration (D-25 O-7):** **administrator pre-registration only** in V1; **dynamic client registration is disabled**. Tenant administrators can **approve, restrict** (scopes, companies, tools, users), **disable and revoke** each registered client and each user's access, individually; every change is audited.
- **On-prem MCP connectivity (D-25 O-9):** **LAN or VPN access by default.** Internet exposure is optional and permitted only through a **documented and independently reviewed deployment pattern** with HTTPS, secure OAuth configuration, a trusted reverse proxy, explicit administrator authorization, rate limiting, monitoring and auditing, appropriate network controls, and completion of **PP-11 and PP-14**. The pattern is a deliverable of the MCP design pack and is reviewed before it is published to customers.
- **Protocol currency (D-25 requirement 8):** the current MCP protocol revision, its authorization specification, the referenced OAuth specifications and the C# SDK compatibility are **verified at implementation time** against official sources and recorded in the design pack and DEPENDENCIES.md; this ADR does not pin a revision.

### 9. Licensing (D-25 O-8)
- All enforcement is **server-side**; CLI binaries contain no licence logic (clients are untrusted). **Standard CLI functionality is included in the product licence**; no separate CLI entitlement.
- Not-entitled product/module → `licence.module_not_entitled` → exit 9. Restricted licence state keeps read and export (ADR-0010).
- **MCP remains an optional licensed module per product** (`mcp` entitlement, ADR-0010).
- **Advanced automation modules are deferred** — commercial packaging and pricing decided later by the owner. Candidates: scheduled automation, advanced bulk operations, integration orchestration, event-driven automation, AI-powered workflows, advanced execution monitoring. **Basic CLI and API functionality is never artificially restricted to create paid modules.**

### 10. Rate limiting
- ASP.NET Core built-in rate limiter (framework). Partitions: per credential (token/PAT id), per user, per client type (`cli`, `mcp`, `web`), plus tighter limits on token, device-authorization and device-polling endpoints, PAT creation, exports and imports. `429` with `Retry-After`; denials logged; limits configurable per deployment with safe defaults.

### 11. Audit (extends ADR-0006)
- Every audit event gains: **`channel`** (`web` | `cli` | `mcp` | `api` | `system` | `operator`), **`client_id`** (OAuth client, e.g. `aliasctl` or a registered MCP client), **`credential_id`** (token family or PAT id — never the token), **`client_version`** (informational). `channel` and `client_id` are **derived server-side from the credential**, never from a client-supplied header.
- Additionally audited: token issuance and refresh-reuse detection, device-code approvals, PAT create/use/revoke/expire, admin revocations, MCP client registration, approval, restriction, disable and revoke per client and user, every MCP call and denial (ADR-0012), every infrastructure command (§3).
- Schema change lands with the first CLI/MCP implementation task (own migration, own branch), not in M1.

### 12. Product-specific limits (D-25 O-10, requirements 9–10)
- **Portal:** **administrative CLI only in V1** (`aliasctl portal …` for portal administrators). **No external Portal user** (customer or supplier) has CLI or MCP access in V1; the authorization server does not issue CLI/MCP tokens to external portal identities.
- **Service:** external customer-portal users follow the Portal rule (no CLI/MCP in V1).
- **HR:** **no HR MCP** until a dedicated legal and security review is completed (Law 09-08/CNDP, D-12); HR CLI capabilities respect **strict field-level and role-based access controls** (confidential fields omitted from output unless the caller's role permits them, same as the API).
- **Alias AI and Alias PB** stay independent (D-11) — no rewrite, no Core dependency; their CLI/MCP interface is evaluated in the **May 2027** integration review. **Alias PB keeps full offline operation**: any future PB CLI works against the local installation without network, and MCP is never required for weighing, tickets or sync.

## Consequences
- **Positive:** one enforcement path (REST + application services) for web, CLI and MCP; products stay independently built, versioned, licensed and shipped; customers script ALIAS in PowerShell/Bash with stable JSON and exit codes; MCP and CLI share the auth server and operation model, so each new product gets both cheaply.
- **Negative / cost:** an OAuth authorization server per product host (new security-critical component, independent review); token store and revocation UI; one login per product deployment until central identity exists (consequence of audience binding); contract manifests and CI drift checks per product; signed multi-OS artefacts with a code-signing certificate (paid — cost presented to the owner first); plugin trust-key management; Arabic terminal rendering is imperfect.
- **Follow-ups:**
  - CLI + auth design pack (operation registry location, token format, credential-store library, parser library, plugin signing/manifest format and key rotation, per-OS plugin-directory ACL checks, i18n resource reuse) before implementation; verify MCP/OAuth specifications and SDK at that time.
  - Code-signing evaluation for the owner: certificate providers, pricing, timestamping, Linux signature scheme, key storage, renewal/revocation — **no purchase before owner approval**.
  - MCP on-prem internet-exposure deployment pattern (documented, independently reviewed).
  - Service accounts / service principals ADR, particularly for Connect and Workflow, before long-running customer integrations rely on personal accounts.
  - HR MCP legal and security review if and when HR proceeds.
  - Threat model: CLI/MCP section in the M1 threat model updated as a pointer; full model in the design pack.
  - ADR-0005's "integration API client tokens" is answered for user-delegated tokens by this ADR; ADR-0008 gains the `code` extension; ADR-0006 gains the audit fields; existing `db provision-roles`/`db migrate` become the first `infra` commands (naming alignment only, behaviour unchanged).
- **Timing (D-24/D-19/D-25):** M1 unchanged. December 2026: this ADR (accepted). After M1: Core + CRM **admin** CLI (login, profiles, users/roles/companies, tokens, licence status, health, connect sync) as bounded tasks that never preempt CRM V1 features, customer pilots or gates; end-user CRM commands alongside approved CRM V1 features; first read-only CRM MCP in February 2027 if capacity allows (D-19), else right after CRM V1; later products in their own milestones; AI/PB evaluated May 2027. If capacity is short, CLI/MCP work slips first. Commercial launch target 30 June 2027 unchanged.

## Verification
- **Contract:** manifest drift check in CI; golden-file tests of JSON output (success, list page, each error class) per command; exit-code mapping test for every problem `code` and HTTP status; JSON key set identical across `--lang fr|en|ar`; **compatibility tests** running the previous release's manifest and golden files against the new release; deprecated commands emit the warning and name the replacement.
- **Authorization (integration tests against the real host + PostgreSQL, Testcontainers):** unauthenticated → 3; expired, revoked, refresh-reused and disabled-user tokens → 3 on the next request; missing scope or permission → 4; foreign company id → 5; forged `X-Alias-Company` or company outside the token set → 4 and audited; module not entitled → 9; MCP disabled by default; permission removed while a token is valid → denied on the next request.
- **Token lifetimes and binding:** issued lifetimes never exceed the §4 maxima; an administrator-configured shorter value is applied; a configured longer value is refused; a token issued by one product deployment is rejected by another (audience); no code path forwards an incoming ALIAS token to another service (architecture test on outbound HTTP clients + MCP token-passthrough test).
- **Parity:** generated from the permissions matrix — for each operation, web (cookie), CLI (bearer) and MCP produce the same allow/deny decision per role and company.
- **CSRF:** cookie-authenticated write without antiforgery → refused; bearer write without antiforgery → accepted; cookie + bearer together → 400; bearer in query string → 401.
- **Credentials:** no token in profile files, logs, process arguments, HTTP traces, error output or diagnostic bundles (automated scan in tests); PAT stored hashed; PAT expiry enforced; admin PAT creation requires MFA re-auth (once PP-02 exists); tenant-wide user-less keys cannot be created.
- **Plugin integrity:** the dispatcher refuses a plugin with a missing, invalid or untrusted-key signature, a plugin whose hash is absent from the signed manifest, a plugin with only an adjacent checksum file, a plugin found on `PATH` or in the current directory, and a plugin directory or file writable by non-administrators (Windows and Linux).
- **MCP administration:** dynamic client registration endpoint absent/disabled; unregistered client refused; disabled or revoked client and user refused on the next call; HR MCP module absent; external Portal identities cannot obtain CLI/MCP tokens.
- **Infrastructure:** refuses without OS privilege; destructive command refuses without matching `--confirm <deployment-id>` (also non-interactive); secrets never read from arguments; outputs contain no secrets or business rows; audit/operator-log entries written; restore refuses a backup from another product, deployment or incompatible version; no HTTP route and no MCP tool maps to an infrastructure command (architecture test).
- **Cross-platform:** CI matrix Windows + Linux (x64) runs CLI end-to-end scripts in PowerShell and Bash (JSON parsed with `ConvertFrom-Json` / `jq`), plus completion scripts.
- **Architecture tests:** `*.Cli` never references persistence/host assemblies; every endpoint and MCP tool maps to a registered operation with a permission; no MCP-exposed write/admin operation outside the approved allow-list.
- **Gates:** pre-production gates **PP-14** and **PP-15** (approved by the owner, D-25, REVIEW-GATES §7) and **PP-11** per product; each requires an **independent security review and actual automated verification** before its applicable production use.

## Decisions (D-25, 2026-11-30)
The owner approved this ADR **with changes**. The former open questions are closed as follows; all are incorporated above.
- **O-1 Executable name:** `aliasctl`, grammar `aliasctl <product> <resource> <action>`; dispatcher `aliasctl`, products `aliasctl-core`, `aliasctl-crm`, `aliasctl-connect`, `aliasctl-ged`, …; `Alias.*` .NET namespaces kept (§1, §2).
- **O-2 Platforms:** Windows x64 and Linux x64 for V1; architecture kept compatible with future ARM64 and macOS builds, no commitment to implement them (§2).
- **O-3 Unattended automation:** user-bound PATs in V1 — named user, minimum scopes, explicit company access, mandatory expiry, immediate revocation, full audit; no shared accounts or tenant-wide unrestricted API keys; non-administrative tokens preferred for unattended scripts; service accounts/principals designed later (Connect, Workflow); the final commercial architecture must not require personal administrator accounts for long-running integrations (§4).
- **O-4 Token lifetimes:** maxima access 10 min, refresh 30 days (admin 12 h), PAT 90 days (admin 30 days); administrators may configure shorter values; immediate revocation, refresh rotation, reuse detection, MFA re-authentication and server-side permission revalidation preserved; tokens audience-bound to the intended product deployment; never forwarded without a separately authorized mechanism (§4).
- **O-5 Code signing:** signed release artefacts required before the first customer CLI release; evaluate Windows signing, trusted timestamping, Linux signatures, signed checksum manifests, signing-key storage, renewal and revocation; providers, pricing and a recommendation are presented to the owner first. **No paid purchase is authorized by D-25** (§2).
- **O-6 Backward compatibility:** deprecated commands kept ≥ two minor releases or six months, whichever is longer, with warnings, replacements, migration documentation, stable JSON and exit codes and automated compatibility tests; earlier removal for breaking security fixes only with documented approval (§7).
- **O-7 MCP client registration:** administrator pre-registration only; dynamic registration disabled; admins approve, restrict, disable and revoke individual clients and users (§8).
- **O-8 Advanced automation modules:** packaging and pricing **deferred**; standard CLI included in the product licence; MCP an optional licensed module per product; basic CLI/API never restricted to create paid modules (§9).
- **O-9 On-prem MCP:** LAN/VPN by default; internet exposure only through a documented, independently reviewed pattern (HTTPS, secure OAuth, trusted reverse proxy, explicit admin authorization, rate limiting, monitoring/audit, network controls, PP-11 and PP-14 complete); infrastructure commands never exposed through HTTP or MCP (§3, §8).
- **O-10 Portal and HR:** Portal administrative CLI only in V1; no external Portal user access through CLI or MCP in V1; no HR MCP until a dedicated legal and security review; HR CLI under strict field-level and role-based access control (§12).
- **Additional requirements 1–10:** plugin signatures verified against trusted keys or a signed manifest, adjacent checksum insufficient (§2); plugin directories admin-only (§2); least privilege for CLI and MCP (§4); explicit authorization for sensitive operations (§4); `--confirm <deployment-id>` is accident prevention, not authorization (§3); no tokens or sensitive data in logs, shell history, arguments, error messages or diagnostics (§4); independent product deployment and licensing preserved (§2); MCP protocol, OAuth specifications and SDK compatibility verified during implementation (§8); Alias AI and Alias PB independent with interface evaluation in May 2027 (§12); full offline operation for Alias PB (§12).
- **Gates:** **PP-14** (CLI/MCP credentials security) and **PP-15** (infrastructure command authorization) approved; both mandatory before their applicable production use, with independent security review and actual automated verification (REVIEW-GATES §7).
- **Scope and timing:** M1 unchanged; CLI and MCP implementation begins after M1 per D-24 and D-19; core product features, customer pilots and mandatory security gates are not delayed; 30 June 2027 commercial launch target unchanged.

**Approval:** accepted by the product owner (D-25). No further general architecture approval is required for this ADR; the final PR merge remains under the owner's control. Still subject to separate owner approval: any paid purchase (code-signing certificate, O-5), each MCP write tool, HR MCP (after legal and security review), the on-prem MCP internet-exposure pattern, future service-account design and any advanced-automation module packaging. Implementation remains bounded by the release, production-access and high-risk-change approval rules in CLAUDE.md.
