# ADR-0001: Record architecture decisions

- Status: **Accepted** (2026-11-25, product owner — Control Room D-01)
- Date: 2026-11-25

## Context
CLAUDE.md requires ADRs for hosting, tenancy, identity and data ownership before implementation, and approval for architecture changes. Work spans many Claude Code sessions, so decisions must be durable and discoverable.

## Decision
- ADRs live in `docs/adr/NNNN-kebab-title.md` using `TEMPLATE.md`, indexed in `docs/adr/README.md`.
- Drafted by the `architect` agent or the lead; status `Proposed` until the human product owner accepts (date + name recorded).
- Accepted ADRs are not rewritten; a new ADR supersedes them.
- The `adr` project skill encodes this procedure.

## Consequences
Every structural choice has a traceable record; reviewers check code against accepted ADRs.

## Verification
Code-reviewer checks ADR conformance; the ADR index is updated at each handover.
