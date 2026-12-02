# ADR-0012: MCP servers for ALIAS products

- Status: **Accepted in principle** (2026-11-28, product owner — Control Room D-19); read-only capabilities approved, every write capability needs separate approval
- Date: 2026-11-28
- Not part of M1 (scope locked by D-02)
- Extended by [ADR-0013](0013-cli-and-mcp-for-every-product.md) (**Accepted** 2026-11-30, owner decisions D-24 and D-25): MCP required for every product, on-prem and cloud; shared OAuth authorization server and operation model with the CLI; MCP clients pre-registered by administrators only (dynamic registration disabled); on-prem MCP reachable on LAN/VPN by default, internet exposure only through a documented, independently reviewed pattern; PP-11 and PP-14 apply per product. This ADR is not rewritten; ADR-0013 answers its open question on on-prem MCP (D-24: on-prem and cloud; D-25 O-9: LAN/VPN by default).

## Context
The product owner wants ALIAS products to be usable through the **Model Context Protocol (MCP)** — e.g. an AI assistant (Claude, Alias AI, a customer's own agent) can search CRM accounts, read a customer's history or, later, log an activity, through a standard interface instead of a custom integration per assistant. This complements Alias AI (D-11: multi-provider AI gateway) and Connect.

Constraints: deny-by-default authorization and company isolation (ADR-0004/0005), audit of every action (ADR-0006), independent deployment and licensing per product (ADR-0002, COMMERCIAL.md), personal data under Law 09-08 / CNDP (D-12), AI tools must not reach real customer data or secrets by default (SECURITY.md).

Distinct from the **development-time** MCP servers Claude Code uses (Playwright, Context7 — docs/CLAUDE-TOOLING.md), which never touch product data.

## Options considered
1. **MCP server module inside each product host** (`Alias.<Product>.Mcp`, Streamable HTTP endpoint `/mcp`), calling the product's application services. Same process, same auth, same audit; deployed and licensed with the product.
2. Separate central "ALIAS MCP gateway" product aggregating all products. One endpoint for customers, but a new shared component that couples products and needs its own identity and data access.
3. No MCP; REST/OpenAPI only and let each AI vendor integrate. Least work, but loses the standard interface the owner wants.

## Decision (proposed)
Option 1, built product by product, starting with CRM. A gateway (option 2) may be reconsidered with Alias AI in May 2027.

- **Implementation:** official MCP C# SDK (package and licence to verify at design time) hosted in the product host; tools are thin adapters over existing application services — **never direct database access, SQL or code execution**.
- **Authentication:** OAuth 2.1 per the MCP authorization specification; the product host is the resource server; tokens are bound to a user, the tenant and an allowed company set; short-lived; revocable (ADR-0005 session revocation applies).
- **Authorization:** exactly the user's existing permissions in the active company — MCP never grants more than the UI/API. Company selection is explicit and validated per call; foreign objects → not found.
- **Read-only first:** e.g. `crm.search_accounts`, `crm.get_account`, `crm.list_activities`, `connect.get_sync_status`. **Write tools** (e.g. `crm.create_account`, `crm.log_activity`) only after separate owner approval, with explicit user confirmation (MCP elicitation), idempotency keys and the same validation as the API.
- **Audit:** every tool call audited (actor, channel `mcp`, client id, tool, redacted arguments, company, outcome); denials audited.
- **Safety:** result-size limits and pagination, rate limits per user and client, static tool descriptions, data returned is treated by clients as untrusted (prompt-injection guidance in docs); no tool returns secrets or credentials.
- **Commercial:** a licensed module (`mcp` entitlement, ADR-0010), **disabled by default**, enabled per tenant by a tenant administrator who accepts the data-processing terms.
- **Data protection:** sending CRM personal data to an external AI provider can be a cross-border transfer — covered in the D-12 legal review before any customer enables it (new pre-production gate PP-11).

## Owner decision and requirements (D-19, 2026-11-28)
- **Timing:** first read-only CRM MCP as part of **CRM V1 (February 2027)**, only after the core CRM features are complete and if capacity allows. If February capacity is insufficient, MCP moves to **immediately after CRM V1** — the CRM pilot is never delayed and quality gates are never reduced for MCP. **M1 is not expanded.**
- **Reusable foundation:** a shared MCP foundation (`Alias.Core.Mcp`) that later products adopt. It provides sign-in checks, permission and company enforcement, audit, rate and size limits, and tool registration conventions.
- **Clients:** compatible external AI assistants — Claude, Alias AI and customer-owned agents.
- **Off by default; licensed as an optional module per product** (`mcp` entitlement).
- **Enforcement on every tool call:** user-level permissions and company isolation, reusing the existing application services and authorization policies; **no direct database access**.
- **Authentication:** secure, scoped, revocable.
- **Limits:** rate limits, pagination and response-size limits.
- **Audit:** every invocation including denials, without sensitive data in logs.
- **Protection:** against prompt injection and unauthorised data extraction.
- **Administration:** tenant-admin controls to enable, disable and revoke MCP access (per client and per user).
- **Dependencies:** supported MCP SDKs only, commercial distribution licences verified.
- **Assurance:** independent security review and automated authorization tests.
- **Gate PP-11 approved:** no customer-data access through external AI assistants until the legal review (D-12) and these security requirements are satisfied.

## Consequences
- One more public interface per product to test, secure and document; the contract (tool list and schemas) is versioned like OpenAPI and checked for drift in CI.
- Requires OAuth authorization-server support (ASP.NET Core Identity alone does not issue OAuth tokens): likely OpenIddict (Apache-2.0) — to be decided in the MCP design pack, ties into the central-identity question in ADR-0005.

## Verification (when implemented)
Acceptance tests mirroring the API ones: unauthenticated → refused; cross-company → not found; permission parity with the REST API; every call audited; rate and size limits enforced; disabled-by-default; write tools refuse without confirmation.

## Open questions (owner)
- Which assistants must be supported first (Claude Desktop/claude.ai connectors, Alias AI, others)?
- Is MCP offered for on-prem installations (local network only) as well as cloud?
