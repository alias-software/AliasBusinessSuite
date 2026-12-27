# Handover: the account list is in alphabetical order

Branch `m1/sort-names`, rebased by the lead onto `main` 494e742 (with #31 and #32).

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

## The lookups by code and by id

Found on 2026-12-26 after the CI failure of PR #33 (run 52011087157), fixed on 2026-12-27 in edc8cae.

**The defect.** For a company that is missing from the statistics of `crm.accounts`, PostgreSQL expects one row. Every index that starts with `company_id` then costs about the same, and PostgreSQL could read the whole company to find one code or one id. This is the case during the first ERP sync or import of a new company, until the next `ANALYZE`. By default autovacuum starts one after changes to 50 rows plus 10 % of the table. The answers were right; only the time was wrong.

**The fix** is in `AccountLookups`, used by the accounts API (code check, `GET /crm/accounts/{id}`) and the ERP port (code check, linked account). No migration, no change to the API or to the company filters.

```sql
SET enable_sort = off;
SELECT a.id FROM crm.accounts AS a
WHERE <company filters> AND a.code IS NOT NULL AND a.code_key >= <key> AND a.code_key <= <key>
ORDER BY a.code_key LIMIT 1;
RESET enable_sort;
```

The lookup by id has the same form on `id` and returns the account. The code is unique per company and the id is unique in the table, so the first row is the only one.

**Why the setting is needed.** The lead chose the ordered form alone (option B), because it had read at most 4 pages in the first measurements. More measurements showed that this is not reliable: in 65 of 192 plans PostgreSQL still read the whole company and sorted the result. It happened without any later index (1 account analysed, then 180,000 new ones: 182,637 pages, 139 to 318 ms), because a code index that has grown insert by insert costs slightly more than a freshly built one. A small later index such as `(company_id)` had the same effect. With `enable_sort = off`, 288 of 288 plans read at most 4 pages, in under 1 ms.

| New company, not in the statistics | Before | Ordered form alone | Ordered form and `enable_sort = off` |
|---|---|---|---|
| 180,000 accounts, 20,000 analysed: by code | 182,626 pages, 146 to 312 ms | at most 4 pages | at most 4 pages |
| 180,000 accounts, 1 analysed: by code | 182,637 pages, 135 to 296 ms | **182,637 pages, 139 to 318 ms** | at most 4 pages |
| 180,000 accounts, 1 analysed: by id | 2,685 pages, 10 to 13 ms | at most 4 pages | at most 4 pages |
| 15,000 accounts, 200,000 analysed: by code | 15,167 pages, 6 to 8 ms | at most 4 pages | at most 4 pages |
| 180,000 accounts, 20,000 analysed, later index on `(company_id)`: by id | 3,819 pages, 22 to 26 ms | 3,819 pages, 23 to 50 ms | at most 4 pages |

PostgreSQL 18.6, disposable containers, autovacuum off. The figures by code are for a code that does not exist. The 288 plans cover four states of the statistics, six index layouts (as migrated, code index last, name index rebuilt, all rebuilt with `REINDEX TABLE CONCURRENTLY`, later index on `(company_id)`, later index on `(company_id, country_code)`), a new and a known company, and keys that exist, do not exist, belong to another company or are higher than all others.

**What is documented (PostgreSQL 18) and what is measured**

- Documented: an index that matches `ORDER BY` returns the first rows directly, while a sort must process all the data (11.4). Equality on the leading columns and a range on the next one always limit the part of a B-tree that is read (11.3). `enable_sort = off` discourages explicit sorts when another method is available (19.7).
- Follows from it: without a sort, the rows must come from an index in the order of the key. Such an index has the key first, or only the company before it, so it is read at that key only. The creation order, `REINDEX` and later indexes that start with `company_id` cannot change this.
- Measured only: that the planner does choose the ordered index in all 288 plans. PostgreSQL gives no written guarantee of a plan.

**Other options**

- **A, `company_id SET STATISTICS 0`:** rejected. The first page of the list went from 28 to 4,748 pages (162 to 236 ms) when 1 account was analysed before 180,000 new ones. For a company in the statistics, page 200 went from 5 to 230 ms and page 590 from 12 to 687 ms.
- **C, no check before the write (evaluated only):** the unique index always decides correctly and the check would disappear. The API already turns that violation into 409 `duplicate-code`, but the failed insert aborts the transaction it shares with the idempotency record. The ERP port already has a savepoint per record, but it would report `constraint:ux_accounts_company_id_code` instead of `conflict:code`, unless it translates the error. C does not help the lookup by id.
- **D, index order:** rejected by the lead, because it relies on an undocumented tie-break.

**Limits**

- **The `UPDATE` that EF sends for a changed account is not covered.** It filters on `id` and `company_id`, and an `UPDATE` has no order to ask for. For a new company of 180,000 accounts (1 analysed) it read 2,790 pages in 31 ms, and 3,914 pages in 24 ms with a later index on `(company_id)`. It runs only when an existing account changes before the next `ANALYZE`. After a large first import, `ANALYZE crm.accounts;` as `alias_migrator` or the administrator removes this cost.
- Each lookup sends two more short commands to the database.
- The setting is restored by `RESET`. After an error, the rollback or the connection pool restores it. The pool does so because Npgsql resets a connection that it takes back; do not set `No Reset On Close`.
- Do not use Npgsql multiplexing or a pooler in transaction mode (PgBouncer) either: the three commands could reach different sessions. Answers would stay correct; only the speed protection would be lost (LK-1).
- If the code index is missing or invalid, PostgreSQL sorts after all: the answer is right, but slow.
- Other tables with several indexes that start with `company_id` can have the same defect. They were not examined.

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
- **It covers companies that are in the statistics.** `AccountLookupPlanTests` covers the others.
- **Other plan tests:** only `AccountNameOrderTests`, which already has its own analysed database.
- 8 targeted classes: 118 passed of 118. Release build: 0 warnings, 0 errors. `dotnet format --verify-no-changes`: exit 0. Semgrep (`p/csharp`, `alias.yml`) on the Database tests: 0 findings.

Not run: the full suite (left to the lead), `scripts/ci.sh`, gitleaks, Trivy, web tests (no change in `web/`). Not tested: a real ICU upgrade, `pg_upgrade`, dump and restore, the check of the database collation.

### Fix of the slow lookups (2026-12-27, code at edc8cae)

- **`AccountLookupPlanTests`:** two companies of 15,000 and 1,000 accounts, created after `ANALYZE`, with autovacuum off for the table. It goes through the API and the ERP port in five index layouts, then replays the commands that the application sent and allows 20 pages per lookup. It also checks the answers for two companies of the same user, and that the ERP transaction has its sort setting back.
- **On the old form it failed** (058b337): 320 to 400 pages by code in three layouts, 320 to 322 by id in two.
- 27 targeted integration classes (accounts, sync, company scope, migrations, plans): 263 passed of 263. `Alias.Crm.Tests` 246 of 246, `Alias.Architecture.Tests` 19 of 19.
- Release build: 0 warnings, 0 errors. `dotnet format --verify-no-changes`: exit 0. Semgrep (`p/csharp`, `alias.yml`) on `src/crm` and the Database tests: 0 findings.
- Not run: the full suite, `scripts/ci.sh`, gitleaks, Trivy.

## Review
Code review at 9afac0b, with the security points: **APPROVE WITH NITS**, no defect in code, migration or tests. SN-1 (operator notes) and SN-3 (commit ids) are corrected above. SN-2 (Info): in the pinned image the `en_US` test case probably sorts by bytes like the C one; the C and Turkish cases prove the independence from the locale.

**Re-review of the slow-lookup fix at f830fa0: APPROVE WITH NITS**, nothing to fix before merge. The two constant commands in `AccountLookups` are a lead decision (2026-12-27), limited to that class. Backlog: LK-2 (Low), a test for an error or a cancellation between `SET` and `RESET`; LK-3 (Info), measure the extra round trips before a large import over a remote database.

## Limits

- One order for all languages: rules specific to a language, such as Turkish `ı` before `i`, are not applied.
- The Arabic article `ال` counts as letters: `الأطلس` is listed under alef.
- Pages are numbered (page and size). An account created or renamed between two requests can still move a row to another page, as before.

## Backlog

- `GET /connect/connections` orders by `DisplayName` with the database's collation and has the same defect. Not changed: outside this task.
- `ILIKE` in the search depends on the database locale (already in the D-40 backlog).
