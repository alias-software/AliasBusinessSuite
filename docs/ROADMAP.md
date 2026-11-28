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
