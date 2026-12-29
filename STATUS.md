# Project status

## Current state (2026-12-29)

**M1 is built and merged. Review gate #2 is in progress.** Target Fri 8 Jan 2027, hard stop Fri 15 Jan 2027 (D-33). Data is synthetic only.

- Gate #2 runs on `main` 58b6c22 (security review, code review, QA).
- Code review: CHANGES REQUIRED, for documentation only. The documents are being updated on branch `m1/10-docs`.
- Security review: APPROVE WITH NITS. No Critical or High finding, and no way found to reach another company's data. Two Medium findings: SEC-G2-1 and SEC-G2-2 below.
- QA: running, no result yet.
- Last recorded CI: PR #37, 20 of 20 gates on GitHub and 64 of 64 browser tests. PR #36, .NET 1506 of 1506 on GitHub.
- Screens approved by the owner on 2026-12-29 (D-14). Each new module is shown to the owner before its look is final.
- The repository is **public** for now (owner's decision). Write no secrets and no personal data.

### Merged pull requests (M1 work)

| PR | Commit | Content |
|---|---|---|
| #2 | 1cd28dd | T01 scaffold and CI gates |
| #5 | c142f65 | T02 database |
| #6 | a1bdf58 | .NET pin, gates PP-12 and PP-13 |
| #8, #9 | 61c0115, 39b0e5f | ADR-0013 accepted; EX-04 gate |
| #10 | 212da51 | T07a web foundation |
| #13, #15, #19 | 064aa62, f77d42e, dfc74e1 | Licence and security policy; dependency fixes |
| #4, #16, #17 | ff074fc, ee315a2, a8a0917 | Dependency bumps |
| #20 | 4ec93f5 | T03 sign-in, sessions, company context |
| #21 | ea4b350 | T06a Connect runtime and mock adapter |
| #23 | 11ca830 | T07b/T08 accounts screens |
| #24 | b99faaa | T04 audit |
| #25 | 1e810ee | T05 accounts API |
| #26, #27, #29 | e2d4bed, eb8180e, 22c38ba | CRM V1 design (D-41, D-42, D-44 to D-46) |
| #28 | 983af4c | T06b sync endpoints |
| #30 | 76e5e05 | Case-insensitive account codes (D-40) |
| #31, #34 | 05844fd, eda93b2 | T09b and T09d web fixes |
| #32 | 494e742 | T09a host serves the web app, demo data |
| #33 | abff781 | Alphabetical account list |
| #36 | ccd1cd6 | Demo package, .NET 10.0.16 |
| #37 | 58b6c22 | T09c Playwright suites and `e2e` gate |

Open PR: #38 (Dependabot, 24 npm packages). Not merged; split it after M1.

### Open decisions and owner actions

| Item | Who | State | Date |
|---|---|---|---|
| D-47 other products | Owner | Answered: "Decide around 1 February, with a measured pace". Until then CRM only, no other product starts, ROADMAP unchanged | about 1 Feb 2027 |
| A-05 Sage sandboxes | Owner | "i ll provide sage x3 access and for sage 100 i ll install it later basically if sage x3 work through api then sage 100 will work so we need only one test which is sage x3". X3 first, access still to come; Sage 100 later. Lead's note to the owner: an X3 test does not prove Sage 100 (web services against Objets Métiers), so Sage 100 needs its own test before that connector is sold. The owner then agreed (2026-12-29): both will be tested. No password in the Control Room or chat | 15 Jan 2027 |
| A-06 accountant and legal adviser | Owner appoints; question lists ready | "i ll do it myself do not worry". D-42 gates stay closed until written validation | 31 Jan 2027 |
| Native review of the Arabic texts (includes `accounts.empty.text`) | Owner | open | before a customer uses them |
| GPL/LGPL packages in the container image (for example glibc); the licence policy refuses them | Owner | open | before an image goes to a customer |
| ADR-0006 amendment on deleting expired audit periods (O-19) | Lead drafts, owner approves | not written | before it applies |
| Proposed gates PP-16, 17, 21, 22 ([proposal](docs/milestones/M1-tasks/T10-gate-proposal.md)) | Owner | proposed | with gate #2 |
| D-05 ERP versions and licensing; D-07 hosting region; D-11 AI/PB repositories | Owner | partly open | see [HISTORY.md](docs/status/HISTORY.md) |

### Known issues (from review gate #2)

Reported by the gate reviews; not re-checked for this summary. **Steps F1 (server) and F2 (web)** come before the first new CRM module. Both started on 29 December instead of 11 January, to gain time (`m2/f1-core`, `m2/f2-web`).

| ID | Severity | Issue | When |
|---|---|---|---|
| SEC-G2-1 | Medium | The container image scan is not a CI gate | before M1 closes (branch `m1/10-gate2`) |
| SEC-G2-2 | Medium | Accepted risks with deployment conditions are missing from the gate register. Wording proposed as PP-16, 17, 21, 22 | owner's approval |
| G2-04 | Medium | Classification of audit fields must be mandatory, also in the Connect port | F1 |
| G2-05 | Medium | The web contract test covers a small part of the contract. Generated types come before the first module. `MeUser.UserName` must be non-null | F2 (web), F1 (server) |
| G2-06 | Medium | The audit coverage test promised by ADR-0006 does not exist | F1 |
| G2-07 | Low | An entity with `CompanyId` but not `ICompanyOwned` escapes the filter test | F1 |
| G2-08 | Low | Migration `CrmFoundation` must rewrite existing names to NFC | F1 |
| SEC-G2-4 | Low | A second tab after a user change can write as the new user while the screen shows the old one. After an antiforgery rejection, check `/auth/me` before the retry | F2 |
| SEC-G2-5 | Low | The search text stays in the address after a session expires | F2 |
| SEC-G2-3 | Backlog | TLS to PostgreSQL is not enforced for a remote database | backlog (proposed PP-21) |
| G2-10 | Low | `SyncRunResponse.status` and `AuditEventItem.outcome` are plain strings in the OpenAPI document; make them enums | F1, before types are generated |
| G2-11 | Nit | Stale comments in `IUnitOfWork.cs` and `AuditFieldChange.cs`; `ToDatabasePrecision` is private and not used by the ERP port; the actor fallback differs in denial paths | backlog |
| SEC-G2-6, SEC-G2-7 | Low | Documents did not match the code (search text in the address, sync limits) | corrected on `m1/10-docs` |
| SEC-G2-8 | Info | A refused company access shows a non-member's user name to that company's auditors (include in PP-06); `AppErrorBoundary` logs the error object to the console; lockfiles are missing from the "gate files changed" list | backlog; the list is with `m1/10-gate2` |

Five foundations for V1:

- Field descriptor: one per entity.
- Lookup helper: one generic helper.
- Web lists and forms: named list and form logic.
- Test kit: a neutral one, not tied to accounts.
- Paging: one paging reader.

Older backlog items and gates stay valid. They are in [HISTORY.md](docs/status/HISTORY.md).

### Next steps

1. Finish gate #2: fix the findings, re-review, record the results here.
2. Close M1 (target 8 Jan).
3. CRM steps F1 and F2 (started), then the modules. Dependabot #38 is split after M1.
4. The question lists are ready for the owner to send: [accountant](docs/compliance/QUESTIONS-COMPTABLE.md), [legal adviser](docs/compliance/QUESTIONS-JURIDIQUE.md).

CRM V1 estimate by the lead (2026-12-29), not a commitment: customer editing and custom fields 11 Jan to 1 Feb; contacts, leads, opportunities, tasks 2 to 11 Feb; quotations, conversion, CSV 12 Feb to 9 Mar; dashboard and search 10 to 15 Mar; review and complete demo on synthetic data 26 Mar; first real customer late April at the earliest. Launch 30 June 2027 unchanged. Basis: longest chain of the delivery plan (about 6.25 to 6.75 times the accounts module), 4 to 6 working days measured for the accounts module, planned at 8. Correct it around 1 February with the measured pace.

### Standing rules for the lead

- The PC has 15.5 GB of memory and will not be upgraded (owner, 2026-12-29). Run one heavy test suite at a time, and at most two build-heavy agents.
- Lead decision, 2026-12-29: web types come from a small generator of our own. `openapi-typescript` 7.13.0 does not support TypeScript 6. Revisit when it does.
- Claude pushes, opens PRs and takes routine decisions without asking, and records them.
- **The owner is still needed for:** merges (or auto-merge), production access, real customer data, ERP writes, purchases and paid dependencies, accepting new security findings, architecture changes (ADR acceptance), destructive operations, changes to the gate register and the roadmap.
- The Docker volumes `alias-crm-demo_*` belong to the owner's demo. Do not touch them. Do not start the demo unless the owner asks.
- Control Room: https://claude.ai/artifact/V1FjeP84Fam9eNGax2tcA2. Read it at session start.
- Before implementing or reviewing, hand over [PITFALLS.md](docs/milestones/PITFALLS.md).

### Where things are

| What | File |
|---|---|
| Decisions | [D-28 to D-47](docs/decisions/2026-12-decisions-D28-D47.md), [earlier](docs/decisions/2026-11-25-owner-decisions.md) |
| ADRs | [docs/adr/README.md](docs/adr/README.md) |
| M1 plan and acceptance tests | [docs/milestones/M1-crm-vertical-slice.md](docs/milestones/M1-crm-vertical-slice.md) |
| Gates | [docs/REVIEW-GATES.md](docs/REVIEW-GATES.md) |
| Threat model | [docs/threat-models/M1-core-connect-crm.md](docs/threat-models/M1-core-connect-crm.md) |
| Run and develop | [DEMO.md](docs/runbooks/DEMO.md), [DEV-SETUP.md](docs/runbooks/DEV-SETUP.md) |
| CRM V1 design | [docs/design/crm/](docs/design/crm/00-overview.md) |
| Roadmap, specifications | [docs/ROADMAP.md](docs/ROADMAP.md), [products/](products/) |

## Handovers (newest first)

Add new handovers here with the template below. Older ones: [docs/status/HISTORY.md](docs/status/HISTORY.md).

## Handover template
Use the `handover` skill: date / milestone / branch / completed work / files changed / actual test commands and results / security findings / decisions / blockers / next task.
