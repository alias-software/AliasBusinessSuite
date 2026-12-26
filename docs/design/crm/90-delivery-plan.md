# CRM V1 — Delivery plan

Status: **Validated by the product owner on 2026-12-26 (D-41), then re-estimated for the owner's accounting and privacy requirements (D-42).** The owner has seen the new sizes (D-44); they remain estimates.

## 1. Sizes
Reference: M1 accounts (API, rules, idempotency, screens, reviews) = **L**. S is about a quarter of L, M about half, XL about double. These are estimates from one completed module, not measurements.

| Id | Work | Size | Needs |
|---|---|---|---|
| **F0** | M1 closed; D-40 case-insensitive codes | — | T06b |
| **F1** | Core helpers, `VersionedWrite`, `Money`, search text, business date, accounts moved to a service | M | F0 |
| **F2** | TypeScript types generated from OpenAPI (postponed to M2 by D-32), table-driven routes, navigation, shared web form and list parts | M | F0 |
| **F3** | Account update, archive, customer page, roles and `db setup-company` | M | F1, F2 |
| **A1** | Contacts | M | F3 |
| **A2** | Leads without conversion | M | F3 |
| **A3** | Conversion | M | A1, A2, B1 |
| **B1** | Pipeline, opportunities, history, board | L | F3 |
| **B2a** | Tax master, starter values, document settings, numbering engine | L | F3 |
| **B2b** | Quotes: calculation with rounding methods, editor, states, snapshots, revisions | XL | B1, B2a; O-17 before the revision part |
| **B3** | Quote print page and templates | M | B2b |
| **B4** | Logo upload | S | B3, O-18 |
| **C1** | Tasks and activities | L | F3; links to B1 and A2 tables |
| **C2** | CSV import and export | L | A1, A2 |
| **C3** | Global search | S | A1, A2, B1 |
| **C4** | Dashboard | M | B1, C1, B2b |
| **P1** | Privacy foundations: marks, holder register, architecture test | S | with F3, A1, A2 |
| **P2** | Privacy administration: requests, approval, export, erasure | L | P1, A2, C1, B2b |
| **P3** | Retention periods, holds, proposal lists | M | P2 |
| **P4** | Every copy: purges, ERP protection, erasure journal, restore | M | P2; purge schedule needs PP-05 |
| **Z** | Review gate, performance baseline, fixes | L | all that is in the release |

**Effect of D-42**

| | Before | After | Difference |
|---|---|---|---|
| Quotes (B items) | 2.25 | 3.75 | +1.5 |
| Privacy (P items) | 0.25 | 2.25 | +2 |
| Whole table | 10.25 | 13.75 | **+3.5, about a third** |

(S = 0.25, M = 0.5, L = 1, XL = 2 times the accounts module.)

**What can wait until just before the first real customer**, without blocking a demonstration on synthetic data: P2, P3, P4 and B4, together 2.25. The demonstration scope is then **11.5**, against 10.25 before D-42. P1 must not wait: adding its rules to finished modules would mean opening each of them again. The Sage rounding comparison (AT-M2-626) also waits, for the sandbox.

## 2. Three tracks

```
Foundation   F1 + F2 ──► F3 ─┬─► Track A (people)     A1 ─► A2 ─► B2a ─► A3
                             ├─► Track B (sales)      B1 ─────► B2b ─► B3
                             └─► Track C (work, data) C1 ─► C2 ─► C3 ─► C4 ─► Z (demonstration)

Before the first real customer:  B4,  P2 ─► P3 + P4 ─► second review gate
```
- P1 is not a separate step: it is done inside F3, A1 and A2.
- **B2a goes to track A**, because it needs only F3 and would otherwise lengthen the longest chain. It must be merged before B2b needs it. If track A is late, B2a comes forward, before A2.
- F1 to F3 come first, on one or two branches. They touch files that all tracks use.
- C1 links to leads and opportunities. If their tables are not merged yet, C1 starts with customer and contact links, and the later migration adds the two columns. This is the main point where tracks touch.
- A3 waits for B1. C2 to C4 can wait without blocking the others.
- Track B is on the longest chain: B1 → B2b, then C4 and B3. A delay there delays the end.
- Each track has its own worktree, implementer and reviewer worktrees (D-35). REVIEW-GATES §6 allows two build-heavy worktrees on this machine, and full integration suites must run one at a time (PITFALLS), so three tracks means three streams of writing with shared test time.

**Files several tracks touch**

| File | Rule |
|---|---|
| `CrmDbContext.cs`, model snapshot | mapping in one class per entity; the snapshot is changed only by the `database` agent |
| `CrmPermissions.cs`, role catalogue | complete list added once in F3 |
| `Program.cs` | one `MapCrmEndpoints()`, one line per module |
| `openapi/crm.v1.json`, generated types | regenerated after each rebase, never merged by hand |
| routes, navigation | table with one entry per feature, created in F2 |
| translations | one file per feature |
| shared UI components | added in F2; later changes go to the lead |

## 3. Migrations
Serialised through the `database` agent, one open migration at a time, merged in this order:

| # | Migration | Track |
|---|---|---|
| 1 | Case-insensitive account codes (D-40) | before M2 |
| 2 | `CrmFoundation`: account columns, search, `pg_trgm` if confirmed | F3 |
| 3 | `CrmContacts` | A |
| 4 | `CrmPipelineOpportunities` | B |
| 5 | `CrmLeads` | A |
| 6 | `CrmTasksActivities` | C |
| 7 | `CrmDocumentSettings` (tax master, settings, templates, numbering) | A (B2a) |
| 8 | `CrmQuotes` | B |
| 9 | `CrmImports` | C |
| 10 | `CrmPrivacy` | after the demonstration |

`CrmDocumentSettings` may move before `CrmLeads` or `CrmTasksActivities`: it depends only on `CrmFoundation`.

D-35 speaks of one migration per track. This plan has several, because a migration written long before its feature would be changed again. The order rule is unchanged. Each migration ships with an upgrade test from the previous schema and row-level-security readiness (PP-01).

## 4. Acceptance tests

| Range | Feature | Range | Feature |
|---|---|---|---|
| AT-M2-001…015 | shared | 501…506 | tasks |
| 101…106 | account update | 521…526 | activities |
| 201…207 | contacts | 601…626 | quotes |
| 301…310 | leads, conversion | 701…708 | dashboard |
| 401…410 | opportunities, pipeline | 801…807 | search |
| 1001…1020 | privacy and retention | 901…912 | CSV |

Mapping to `products/CRM.md`: lead conversion → 301 to 310; stage history and permissions → 401 to 404, 005; duplicate sync prevented → M1 tests AT-M1-11 and 19, still run, plus 103; quote totals → 601 to 603, 615 and 616.

`qa` writes each feature's tests first. After F3, `qa` also needs a seeder extension with the shared synthetic data set, and `performance` a generator for the baseline volume.

## 5. Compared with the roadmap
The roadmap puts CRM work in January and the CRM pilot and release gate in February 2027. D-35 estimates the full scope around the end of February, not guaranteed. M1 itself now targets 8 January, with 15 January as the hard stop (D-33).

Sum of the table: about 14 times the accounts module, of which 11.5 for the demonstration. Three tracks do not divide this by three.

**Longest chain to the demonstration:** F1 → F3 → B1 → B2b → C4 → Z, about 5.5 times the accounts module. It does not grow only if track A delivers B2a in time; if B2a falls to track B, the chain becomes 6.5. **To the first real customer**, B2b is followed by P2, P3 or P4, and a second review gate, so the chain is about 7 to 8, without counting the external reviews and gates.

I considered full scope by the end of February unlikely before D-42. **With a third more work it is more unlikely still**, for these reasons:
1. M1 accounts took longer than planned because of review rounds; the template reduces this but does not remove it.
2. January also holds the X3 and Sage 100 sandbox work, minimum Core, and the job runner.
3. A pilot **with real customer data** also needs gates outside this pack: at least PP-01 to PP-08, PP-12, PP-13 and PP-15, and the new PP-18 (accountant), PP-19 (restore) and PP-20 (purges). P2 to P4 deliver a part of them. In addition, **no feature today lets a customer create companies, users and roles**. That is minimum Core work, not part of this pack, and a pilot needs it.

A demonstration with synthetic data depends on none of point 3.

## 6. If time runs short
Order of cuts proposed to the owner (**O-16**). Each can follow right after V1 without redesign.

| Cut | Saves | Consequence |
|---|---|---|
| 1. Global search | S | list search in every screen remains |
| 2. Import of leads; export of opportunities and quotes | S | customers and contacts stay, which pilots need to start |
| 3. Dashboard reduced to tasks, open opportunities and pending quotes | S | fewer figures |
| 4. Board view | S to M | list with stage filter and "Move to…" remains |
| 5. Document discount on quotes | S | line discounts remain; simpler VAT |

D-42 does not change this order. Within the new scope, extra template layouts could go first (one layout instead of two), a small saving. The owner's list does not name P2 to P4 as cuts: they can move after the demonstration, but not after the first real customer.

**Not to be cut:** permissions, company isolation, audit, stage history, conversion atomicity, quote totals and numbering, the provisional-value lock, privacy foundations (P1), languages, accessibility, review gates.
Not proposed either: quotes as a whole. They are in the acceptance scenarios, so removing them changes `products/CRM.md` and is the owner's decision. It would be the largest saving (XL).

## 7. Risks

| Risk | Answer |
|---|---|
| The accountant's answers come late | values are data, methods are settings; quotes are built and accepted **for synthetic data** on the provisional defaults, while PP-18 stays closed |
| The accountant wants a calculation outside the nine combinations | one class and its tests change; issued quotes keep their snapshot |
| No combination matches Sage | possible until the sandbox is available (D-05); no compatibility claim before |
| O-01 is reopened after the start | decided by D-41; every list, count and test depends on it |
| Search too slow at 300,000 contacts | measured in C3; index, then a 3-character minimum |
| Legal answers require deletion instead of anonymisation | one erasure service with one holder per module; nothing is erased without a person's approval |
| P2 to P4 are postponed and then forgotten | gates PP-06, PP-19 and PP-20 block real data |
| ADR-0006 is not amended in time (O-19) | no effect on the demonstration; blocks PP-06, therefore real data |
| Ports and memory on one machine | one full integration suite at a time; CI is the reference |
