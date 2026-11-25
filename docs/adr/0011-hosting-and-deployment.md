# ADR-0011: Hosting and deployment topology (partially open)

- Status: Proposed — hosting provider/region open (D-07, decided after legal review D-12)
- Date: 2026-11-25

## Decision (proposed)
- Each product host builds into (a) a Linux container image (non-root, minimal base, healthcheck) and (b) a self-contained Windows build runnable as a Windows Service for on-prem sites without Docker.
- Dev/demo: `deploy/compose.dev.yml` (PostgreSQL + product host) with synthetic data only.
- Cloud: one isolated stack per tenant (ADR-0004) — provider and region pending D-07 (CNDP cross-border transfer rules make "Morocco vs EU region" a legal as well as technical decision).
- Product-owner constraints (D-07, 2026-11-25): **provider-independent** (no mandatory dependency on one cloud's proprietary services); compatible with Moroccan and European providers; **Morocco preferred** for the initial cloud region subject to technical, financial and legal evaluation; EU hosting later only within Law 09-08/CNDP rules; independent deployment and dedicated database per customer; Docker for cloud, Windows Service for on-prem; encrypted backups with tested restore. No paid hosting or cloud resources without owner approval.
- Configuration via environment variables / secret store; no secrets in images.
- Backups: PostgreSQL logical + physical backups, encrypted; restore test is a release gate (QUALITY.md).
- Release artefacts signed; update packages verified before install (SECURITY.md).

## Open questions
D-07 provider/region; RPO/RTO targets; support/maintenance windows; on-prem minimum Windows Server and PostgreSQL versions.
