# Handover: the account list is in alphabetical order

Branch `m1/sort-names`, rebased by the lead onto `main` 05844fd (with #31).

## The rule

`GET /crm/accounts` orders accounts by name with the PostgreSQL collation `und-x-icu`, then by id. The order is the same for every user, interface language and database locale.

- Accents and case count only when the letters are equal: `Cedre`, `cèdre`, `Cèdre`, `Coquille`, `Côte Ouest`, `Écureuil`.
- Punctuation comes first, then digits, Latin names and Arabic names.
- Digits are compared one by one: `10 Rives` comes before `2 Rives`.
- Accounts with the same name are ordered by id, so no page loses or repeats one.

**Why `und-x-icu`:** the PostgreSQL 18 documentation calls it the ICU root collation, "a reasonable language-agnostic sort order". It is predefined and deterministic. In the pinned image (PostgreSQL 18.6, Alpine 3.24) it is present, version 153.136, in databases created with the C, en_US and Turkish ICU locales. The collation `unicode` has the same behaviour; `und-x-icu` was the lead's choice.

## What changed

- `AccountNames.InNameOrder`: the order of the list, used by the endpoint.
- **Migration `20261226211133_AccountNameOrder`** (CRM) replaces the index `ix_accounts_company_id_name` with `ix_accounts_company_id_name_id`:

  ```sql
  CREATE INDEX ix_accounts_company_id_name_id ON crm.accounts (company_id, name COLLATE "und-x-icu", id);
  ```

  `Down` restores the old index. The `name` column keeps its collation, so equality and search do not change. No data or rights change, nor does the API contract.

## Operator notes

- **Migration:** stop the application first. The table is locked for reads and writes while the index is built. On a development machine the build took 0.6 s for 200,000 synthetic accounts of one company. The 30 s limit per command described in `D40-handover.md` applies here too.
- **Requirement:** PostgreSQL built with ICU and a UTF-8 database. The official images have ICU.
- **After any change of the PostgreSQL image or of ICU, check the collation version.** A new Alpine base can bring a new ICU even when the PostgreSQL version stays the same. The order may then differ from the one stored in the index, and the list can show accounts in the wrong place, or repeat or miss some from one page to the next. No data is damaged, and `REINDEX` repairs it. PostgreSQL logs `collation "und-x-icu" has version mismatch`.

  Run this in every ALIAS database. No row means that **this index** needs nothing, except after `pg_upgrade` (below):

  ```sql
  SELECT DISTINCT c.collname, d.objid::regclass AS index_name
  FROM pg_depend d
  JOIN pg_collation c ON d.refclassid = 'pg_collation'::regclass AND d.refobjid = c.oid
  WHERE d.classid = 'pg_class'::regclass AND c.collversion <> pg_collation_actual_version(c.oid);
  ```

  If it lists the index, stop the application and run these two commands in this order, as the PostgreSQL administrator. `alias_migrator` cannot run the second one, because it does not own the collation.

  ```sql
  REINDEX INDEX crm.ix_accounts_company_id_name_id;
  ALTER COLLATION pg_catalog."und-x-icu" REFRESH VERSION;
  ```

  `REFRESH VERSION` only records the new version and removes the warning. It does not check or rebuild the index.
- **The database's own collation needs a separate check.** Other text indexes, unique ones included, use the default collation of the database. If that one comes from ICU and has changed, a stale unique index can accept a duplicate. This risk existed before this change.

  ```sql
  SELECT datname FROM pg_database
  WHERE datname = current_database() AND datcollversion <> pg_database_collation_actual_version(oid);
  ```

  If it returns the database, stop the application, run `REINDEX DATABASE <name>;`, then `ALTER DATABASE <name> REFRESH COLLATION VERSION;`.
- A dump and restore builds the index again by itself.
- **After `pg_upgrade`, always run the `REINDEX INDEX` above, whatever the check says.** The index files are copied as they are, while the new cluster probably records the new ICU version, so the check can return no row for a stale index. From the review, not tested.

## Open defect: the lookup by code can read a whole company (from this branch)

Found on 2026-12-26 after the CI failure of PR #33 (run 52011087157). **Not fixed: it needs a new migration, for the lead to decide.**

**Cause.** The accounts API and the ERP port check that a code is free before they write. For a company that is missing from the statistics of `crm.accounts`, PostgreSQL expects one row and gives `ux_accounts_company_id_code` and `ix_accounts_company_id_name_id` the same cost. In the three bad cases below, it took the index that was created last. On `main` that is the code index, created by D-40. This branch creates the name index after it, so the name index wins and PostgreSQL reads every account of the company to compare the code. The answer stays right; only the time changes.

**Measured** in a disposable PostgreSQL 18.6 with the migrated schema and autovacuum off. Each figure is one lookup of a free code, by the API and by the ERP port, second run. "Pages" are the 8 kB buffers read, all from memory. For `main`, the old index was built first and the code index last.

| Accounts and statistics | `main` | This branch |
|---|---|---|
| 200,000 (one company of 180,000, twenty of 1,000), never analysed | not measured in this order | code index, 3 pages, 0.1 ms |
| 215,000 (the same and one more company of 15,000), analysed | code index, 3 pages, under 0.1 ms | code index, 3 pages, under 0.1 ms |
| 20,000 analysed, then a new company of 180,000 | code index, 3 pages, 0.05 ms | **name index, 182,654 pages, 128 to 454 ms** |
| 1 account analysed, then a new company of 180,000 | code index, 3 pages, under 0.1 ms | **name index, 182,624 pages, 114 to 537 ms** |
| 200,000 analysed, then a new company of 15,000 | code index, 3 pages, under 0.1 ms | **name index, about 15,200 pages, 3 to 19 ms** |

- **When it happens:** the first ERP sync or import of a new company. Every new record is checked, so the cost grows with the square of the number of accounts.
- **When it ends:** at the next `ANALYZE` of the table. By default autovacuum starts one after changes to 50 rows plus 10 % of the table. In the last case 15,000 new accounts out of 200,000 are not enough, so the state lasts until more rows change. This was seen in a container with autovacuum on: no `ANALYZE` followed within 15 s, with a check every 5 s.
- **Lookup by id** has the same kind of tie, and this branch improves it. New company of 180,000: 181,634 pages on `main`, 4 here. New company of 15,000: 15,089 pages on `main`, 239 here.

**Proposal, before the merge:** a new CRM migration that drops and creates `ux_accounts_company_id_code` again with the same definition, so that it is again the last one. Its `Down` must do the same, because rolling back `AccountNameOrder` creates the old name index last. With the code index rebuilt last, all three bad cases above went back to 3 pages and under 0.1 ms. The rebuild took 0.16 s for 215,000 accounts. A test with a new company added after `ANALYZE` should come with it.

**Limits of that proposal:** it relies on how PostgreSQL breaks a tie, which is not documented. `REINDEX ... CONCURRENTLY` of the name index may change the order again (not tested); the plain `REINDEX` of the operator notes keeps it. Two sturdier options for later: a lower `autovacuum_analyze_scale_factor` on `crm.accounts`, or no check before the write, leaving the decision to the unique index alone.

**Until it is fixed,** after a large first import run `ANALYZE crm.accounts;` as `alias_migrator` or the administrator.

## Results

2026-12-26, code at fa7f6da (de7cb1e after the rebase, same `src` and `tests`).

| Check | Result |
|---|---|
| The 6 new tests before the change (6c3f12f, now 60b5238) | 6 failed of 6 |
| Targeted integration tests after the change (13 classes: name order, migrations, account codes, account reads and isolation, search, OpenAPI, privileges, provisioning, seeder) | 123 passed of 123 |
| `dotnet build AliasBusinessSuite.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | exit 0 |
| Semgrep 1.185.0, `p/csharp` and `.semgrep/alias.yml`, on `src/crm` and `tests/Alias.Crm.IntegrationTests/Database` | 0 findings |

- **Query plan:** the test captures the query the endpoint sends and explains it with 2 × 3,000 accounts and default planner settings. The plan is an index scan on `ix_accounts_company_id_name_id` with a condition on `company_id`, and no sort.
- **Version mismatch:** simulated in a disposable container by changing the recorded version. The warning, the check query, `REINDEX` and `REFRESH VERSION` behave as described above.

### Plan test of the lookup by code (after PR #33)

- **CI failure reproduced:** with `enable_seqscan = off` and the old test's query, PostgreSQL chose the name index on an empty table and on tables of 1, 5, 30, 300 and 1,000 accounts with codes, analysed or not. With 100 accounts it chose the code index.
- **New test:** `AccountCodeIndexTests` has its own database, 2 × 3,000 accounts with codes, `ANALYZE` and default planner settings. It explains the queries that the accounts API and the ERP port really send. Reading the company instead costs 211 against about 8, so there is no tie.
- **It still catches both mistakes** (throwaway changes, reverted): without the index filter, 1 of 1 failed; with the comparison under `pg_c_utf8`, 1 of 1 failed.
- **It does not cover the open defect above:** its companies are in the statistics.
- **Other plan tests:** only `AccountNameOrderTests`, which already has its own analysed database.
- 8 targeted classes: 118 passed of 118. Release build: 0 warnings, 0 errors. `dotnet format --verify-no-changes`: exit 0. Semgrep (`p/csharp`, `alias.yml`) on the Database tests: 0 findings.

Not run: the full suite (left to the lead), `scripts/ci.sh`, gitleaks, Trivy, web tests (no change in `web/`). Not tested: a real ICU upgrade, `pg_upgrade`, dump and restore, the check of the database collation.

### Fix of the slow lookups: measurements before the pause (2026-12-26)

Written by the lead from the output of the stopped `database` agent. PostgreSQL 18.6 in two disposable containers, autovacuum off, one run per case. No product code is changed yet.

| Case (company missing from the statistics, 180,000 accounts) | Today | A: `company_id SET STATISTICS 0` | B: new form of the lookups |
|---|---|---|---|
| Lookup by code, name index created last | 182,021 to 182,024 pages, 144 to 172 ms | 3 pages, under 0.2 ms | 3 pages, under 0.2 ms |
| Lookup by id, only 1 account analysed before | 2,072 to 2,685 pages, 9 to 13 ms | 4 pages, under 0.2 ms | 4 pages, under 0.2 ms |
| First page of the list, only 1 account analysed before | 28 pages, under 0.2 ms | **4,748 pages, 162 to 236 ms** | not affected |

- **A makes other queries slower**, also for a company that is in the statistics: page 200 of the list goes from 5 to 230 ms, and page 590 from 12 to 687 ms.
- **B read 3 or 4 pages or fewer in every case measured**, with both index orders. **Direction for the resume: B.** To confirm by the implementer, with the documentation behind it.
- Form B, by code: `SELECT EXISTS (SELECT 1 FROM (SELECT id, code_key FROM crm.accounts WHERE <company> AND code IS NOT NULL AND code_key >= :key ORDER BY code_key LIMIT 1) s WHERE s.code_key = :key AND s.id <> :id)`. The code is unique per company, so the first row is enough.
- Form B, by id: `SELECT * FROM (SELECT ... WHERE <company> AND id >= :id ORDER BY id LIMIT 1) s WHERE s.id = :id`.
- **Still to do:** B in the application, written once; the same check for the other lookups that filter on company and id; tests with a company created after `ANALYZE`, both index orders and an unknown code; option C (evaluation only); then code re-review, rebase onto `main`, full suite, push.

## Review
Code review at 9afac0b, with the security points: **APPROVE WITH NITS**, no defect in code, migration or tests. SN-1 (operator notes) and SN-3 (commit ids) are corrected above. SN-2 (Info): in the pinned image the `en_US` test case probably sorts by bytes like the C one; the C and Turkish cases prove the independence from the locale.

## Limits

- One order for all languages: rules specific to a language, such as Turkish `ı` before `i`, are not applied.
- The Arabic article `ال` counts as letters: `الأطلس` is listed under alef.
- Pages are numbered (page and size). An account created or renamed between two requests can still move a row to another page, as before.

## Backlog

- `GET /connect/connections` orders by `DisplayName` with the database's collation and has the same defect. Not changed: outside this task.
- `ILIKE` in the search depends on the database locale (already in the D-40 backlog).
