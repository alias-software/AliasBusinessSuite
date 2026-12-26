# CRM V1 — Delivery plan

Status: **Validated by the product owner on 2026-12-26 (D-41): O-01 to O-16 as recommended.** O-07, O-08 and O-13 still need confirmation from the accountant and the legal adviser.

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
| **B2** | Quotes: calculation, settings, editor, numbering, states | XL | B1, O-07, O-08 |
| **B3** | Quote print page | S | B2, O-15 |
| **C1** | Tasks and activities | L | F3; links to B1 and A2 tables |
| **C2** | CSV import and export | L | A1, A2 |
| **C3** | Global search | S | A1, A2, B1 |
| **C4** | Dashboard | M | B1, C1, B2 |
| **P1** | Anonymisation of contacts | S | A1, O-13 |
| **Z** | Review gate, performance baseline, fixes | L | all |

## 2. Three tracks

```
Foundation   F1 + F2 ──► F3 ─┬─► Track A (people)     A1 ─► A2 ─► A3 ─► P1
                             ├─► Track B (sales)      B1 ─────► B2 ─► B3
                             └─► Track C (work, data) C1 ─► C2 ─► C3 ─► C4 ─► Z
```
- F1 to F3 come first, on one or two branches. They touch files that all tracks use.
- C1 links to leads and opportunities. If their tables are not merged yet, C1 starts with customer and contact links, and the later migration adds the two columns. This is the main point where tracks touch.
- A3 waits for B1. C2 to C4 can wait without blocking the others.
- Track B is on the longest chain: B1 → B2, then C4 and B3. A delay there delays the end.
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
| 7 | `CrmQuotes` | B |
| 8 | `CrmImports` | C |

D-35 speaks of one migration per track. This plan has two for A, two for B and two for C, because a migration written long before its feature would be changed again. The order rule is unchanged. Each migration ships with an upgrade test from the previous schema and row-level-security readiness (PP-01).

## 4. Acceptance tests

| Range | Feature | Range | Feature |
|---|---|---|---|
| AT-M2-001…015 | shared | 501…506 | tasks |
| 101…106 | account update | 521…526 | activities |
| 201…207 | contacts | 601…611 | quotes |
| 301…310 | leads, conversion | 701…708 | dashboard |
| 401…410 | opportunities, pipeline | 801…807 | search |
| | | 901…912 | CSV |

Mapping to `products/CRM.md`: lead conversion → 301 to 310; stage history and permissions → 401 to 404, 005; duplicate sync prevented → M1 tests AT-M1-11 and 19, still run, plus 103; quote totals → 601 to 603.

`qa` writes each feature's tests first. After F3, `qa` also needs a seeder extension with the shared synthetic data set, and `performance` a generator for the baseline volume.

## 5. Compared with the roadmap
The roadmap puts CRM work in January and the CRM pilot and release gate in February 2027. D-35 estimates the full scope around the end of February, not guaranteed. M1 itself now targets 8 January, with 15 January as the hard stop (D-33).

Sum of the table (S = 0.25, M = 0.5, L = 1, XL = 2): about 10 times the accounts module. Three tracks do not divide this by three. The longest chain, F1 → F3 → B1 → B2 → C4 → Z, is about 5.5 times the accounts module on its own. **I consider full scope by the end of February unlikely**, for three reasons:
1. M1 accounts took longer than planned because of review rounds; the template reduces this but does not remove it.
2. January also holds the X3 and Sage 100 sandbox work, minimum Core, and the job runner.
3. A pilot **with real customer data** also needs gates outside this pack: PP-01, 02, 03, 04 and 07, the legal review PP-08, plus the purge of idempotency records. In addition, **no feature today lets a customer create companies, users and roles**. That is minimum Core work, not part of this pack, and a pilot needs it.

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

**Not to be cut:** permissions, company isolation, audit, stage history, conversion atomicity, quote totals and numbering, languages, accessibility, review gates.
Not proposed either: quotes as a whole. They are in the acceptance scenarios, so removing them changes `products/CRM.md` and is the owner's decision. It would be the largest saving (XL).

## 7. Risks

| Risk | Answer |
|---|---|
| The accountant's answers (O-07, O-08) come late | rules are data or isolated in one class; B2 can start, but not be accepted |
| O-01 changes after the start | decide before F3; every list, count and test depends on it |
| Search too slow at 300,000 contacts | measured in C3; index, then a 3-character minimum |
| Legal answers require deletion instead of anonymisation | P1 is last and isolated; no automatic deletion before |
| Ports and memory on one machine | one full integration suite at a time; CI is the reference |
