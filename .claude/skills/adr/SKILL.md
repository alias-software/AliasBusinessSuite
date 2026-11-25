---
name: adr
description: Use when an architecture, stack, dependency, tenancy, identity, data-ownership, integration, security or deployment decision needs to be made or changed. Creates or updates an Architecture Decision Record in docs/adr/.
---

# Architecture Decision Record

1. Check docs/adr/README.md for an existing ADR on the topic. Changing an accepted decision = new ADR that supersedes the old one (update both statuses); never silently rewrite an accepted ADR.
2. Copy docs/adr/TEMPLATE.md to `docs/adr/NNNN-kebab-title.md` with the next free number.
3. Fill: context (cite specs/docs), options considered (at least two, with trade-offs incl. license and cost), decision, consequences, verification (how tests/CI prove it), open questions.
4. Status is `Proposed`. Only the human product owner changes it to `Accepted` (record date and who in the ADR).
5. Add the row to the index in docs/adr/README.md.
6. Versions and licenses: cite the official source checked, or mark "to verify". Do not invent version numbers.
7. Prefer delegating drafting to the `architect` subagent for non-trivial decisions.
