# Roadmap — target June 30, 2027
December 2026: shared template, design, auth, licensing, test pipeline; collect pilot requirements.
January: minimum Core and Connect; prove Sage X3 and Sage 100 integration in sandbox; start CRM. Intacct adapter discovery.
February: CRM V1 pilot and release gate; start GED and Workflow.
March: GED and Workflow V1; start BI.
April: BI V1, Service pilot, start Maintenance.
May: Maintenance and Portal pilots; HR/WMS feasibility; evaluate AI/PB readiness.
June: stabilize, security/restore tests, packages, commercial materials and launch. HR/WMS conditional.
Production targets: Core, Connect, CRM, GED, Workflow, BI. Pilot or commercial V1 if gates pass: Service, Maintenance, Portal, AI, PB. HR/WMS are stretch goals. Dates are targets not guarantees. Review capacity weekly. If behind, cut scope or defer product, never skip release gates. Validate demand with interviews and paid pilots. No more than one primary new product per human owner at a time; parallel agents handle bounded tasks.

Decision 2026-11-28 (D-19, ADR-0012): first read-only CRM MCP server within CRM V1 in February 2027 after the core CRM features, if capacity allows; otherwise immediately after CRM V1. Never delays the CRM pilot or reduces gates. Write capabilities need separate approval. Gate PP-11 applies before any customer data reaches external AI assistants.

Decision 2026-11-29 (D-24) and 2026-11-30 (D-25, ADR-0013 accepted with changes): every product is CLI- (`aliasctl <product> <resource> <action>`) and MCP-compatible. Timing — **M1 unchanged**; implementation starts after M1 per D-24 and D-19; launch target 30 June 2027 unchanged:
- December 2026: ADR-0013 accepted (D-25); CLI + authorization-server design pack after M1 closes; code-signing providers and prices presented to the owner before any purchase.
- After M1 (January 2027): Core and CRM **administrator** CLI foundation (login, profiles, users/roles/companies, tokens, licence status, health, Connect sync) and the shared OAuth authorization server, as bounded tasks that never preempt minimum Core/Connect or CRM features.
- February 2027: **end-user** CRM commands only alongside approved CRM V1 features; first read-only CRM MCP if capacity allows (D-19), else immediately after CRM V1.
- March–May 2027: GED, Workflow, BI, Service, Maintenance, Portal add CLI commands (and optional read-only MCP) inside their own milestones — Portal administrative CLI only, no external Portal user CLI/MCP in V1; HR/WMS only if those products proceed, and no HR MCP before a dedicated legal and security review.
- May 2027: evaluate Alias AI and Alias PB CLI/MCP in the D-11 integration review (no rewrite, no Core dependency, PB fully offline).
- June 2027: CLI/MCP included in the independent security review and release gates (PP-09, PP-11, PP-14, PP-15 — PP-14/PP-15 approved by D-25); signed CLI artefacts before the first customer CLI release.
CLI/MCP never delay core features, pilots or security gates; when capacity is short they are cut or deferred first.
