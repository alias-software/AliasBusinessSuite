# ALIAS Development Factory
Build proprietary, ERP-independent commercial software. Target launch June 30, 2027. French default, English and Arabic RTL. Read README.md, docs/ROADMAP.md and docs/ARCHITECTURE.md first. Before implementing any feature read the relevant product specification and applicable rules. Core and Connect are built only as needed for CRM initially.
## Mandatory workflow
Inspect repository; identify missing decisions; propose bounded milestone and acceptance tests; obtain approval for architecture changes, destructive operations, production access and new paid dependencies. Implement in small branches; run tests and security checks; record actual results and limitations in STATUS.md. Never fabricate completion. No production credentials, customer data or direct ERP writes without explicit authorization. Do not rewrite existing Alias AI or PB merely to standardize them. Keep each product independently deployable and licensable. Use private repositories and review third-party licenses. Do not disable security checks to pass builds.
## References
- docs/ROADMAP.md: dates, priorities and release gates
- docs/ARCHITECTURE.md: stack and boundaries
- docs/SECURITY.md: security requirements
- docs/UI-UX.md: design system
- docs/QUALITY.md: tests and release gates
- docs/COMMERCIAL.md: licensing and deployment
- docs/AI-WORKFLOW.md: agents and tooling
- products/: product specifications
- STATUS.md: durable handover

## Claude-only execution
Claude Code is the sole AI development environment. Create project-scoped subagents in `.claude/agents/` before implementation, using the installed Claude Code version's supported agent format. Define architect, backend, frontend/UI, integration, security reviewer, code reviewer, QA, DevOps and documentation agents. Review agents must be separate from the implementing agent, use read-only tools where practical, and report findings with severity, file/line, evidence and remediation. The lead agent assigns fixes and requests re-review. Human approval remains mandatory for release, production access and high-risk changes. Separate worktrees for parallel implementation; no shared migration edits. Do not assume subagent review is equivalent to independent human audit.
