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

Not run: the full suite (left to the lead), `scripts/ci.sh`, gitleaks, Trivy, web tests (no change in `web/`). Not tested: a real ICU upgrade, `pg_upgrade`, dump and restore, the check of the database collation.

## Review
Code review at 9afac0b, with the security points: **APPROVE WITH NITS**, no defect in code, migration or tests. SN-1 (operator notes) and SN-3 (commit ids) are corrected above. SN-2 (Info): in the pinned image the `en_US` test case probably sorts by bytes like the C one; the C and Turkish cases prove the independence from the locale.

## Limits

- One order for all languages: rules specific to a language, such as Turkish `ı` before `i`, are not applied.
- The Arabic article `ال` counts as letters: `الأطلس` is listed under alef.
- Pages are numbered (page and size). An account created or renamed between two requests can still move a row to another page, as before.

## Backlog

- `GET /connect/connections` orders by `DisplayName` with the database's collation and has the same defect. Not changed: outside this task.
- `ILIKE` in the search depends on the database locale (already in the D-40 backlog).
