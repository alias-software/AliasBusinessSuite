# D-40 handover: account codes are case-insensitive within a company

Branch `m1/d40-account-codes`. Acceptance tests were written first by QA (952ea28).

## What changed

- **Migration `20261226201027_AccountCodeIgnoresCase`** (CRM). In one transaction it locks `crm.accounts`, stops on data that breaks the rule, rewrites decomposed codes to NFC, adds the generated column `code_key`, and moves the unique index `ux_accounts_company_id_code` to `(company_id, code_key)`. The index keeps its name and its filter `code IS NOT NULL`. No grant changes.
- **`AccountRules.NormalizeCode`**: a code is trimmed and put in NFC before its length is checked. Its case is never changed. It uses the new `UnicodeText.ToNfc`, which never throws: an unpaired surrogate stays a validation error. A value of more than 4 × 30 code points cannot fit in 30 after NFC, so it is not normalised and gets the usual `max_length` error (fix round 1).
- **`AccountCodes.WithCode`**: the one query that looks for an account by code, used by the accounts API (409 `duplicate-code`) and the ERP port (`conflict:code`). PostgreSQL computes the key of the searched code. There is no .NET case folding.
- **Search** (`GET /crm/accounts?search=`): the text is put in NFC. Names are stored as typed, so a name is also searched with the text as typed; otherwise decomposed names would no longer be found. That second comparison is left out when the typed text is already in NFC. The limit of 100 characters counts the NFC form.
- The OpenAPI document, the web client and the packages do not change.

## When two codes are the same code

`normalize(casefold(normalize(code) COLLATE "pg_unicode_fast"))`: Unicode full case folding between two NFC normalisations. The key is compared under `"C"`. Both collations are built into PostgreSQL, so the locale of the database or server plays no part.

- Same code: `CLI-1` and `cli-1`; `É` and `é`, composed or decomposed; `ß`, `ẞ`, `SS` and `ss`; `ς`, `σ` and `Σ`; `ſ` and `S`.
- Different codes: `É` and `E`; full-width `Ａ` and `A`; Turkish `İ` and `ı`, which are both different from `i` and `I`.

## Operator notes

- **Requirements:** PostgreSQL 18 and a UTF-8 database. Without them the migration fails and changes nothing.
- **Stop the application first.** The migration rewrites the table and locks it for reads and writes until it ends. It also waits for every open transaction on `crm.accounts`.
- **Time limit:** each command of the migration is cancelled after 30 s, the default command timeout of Npgsql; waiting for the lock counts. The migration is then rolled back and can be run again. For a large table, add `Command Timeout=600` to the `AliasMigrator` connection string. A probe with 200,000 synthetic accounts, all needing the NFC rewrite, took 5 s on a development machine.
- **NFC rewrite:** the visible text stays the same. `updated_at` and `updated_by` do not change, and **no audit event is written**. To keep a list, run the last query below before the migration.
- **Rollback** (`Down`) restores the old column set and index. Codes stay in NFC: the decomposed form is not restored.
- **After a major PostgreSQL upgrade that changes Unicode data** (`pg_upgrade`): the stored keys may be out of date. This statement recomputes the column and rebuilds its index; it takes the same lock. It fails if two codes have become the same code. A dump and restore recomputes the keys by itself.

  ```sql
  ALTER TABLE crm.accounts ALTER COLUMN code_key
      SET EXPRESSION AS (normalize(casefold(normalize(code) COLLATE "pg_unicode_fast")));
  ```

### If the migration stops

The error gives the company id and the account ids, at most 20 groups and 20 accounts per group, with the totals. It contains no code, name or other data. The CRM migration is rolled back as a whole; Core and Connect migrations that ran before it stay applied. These queries give the full lists:

```sql
-- Same code within a company
SELECT company_id, array_agg(id ORDER BY id) AS account_ids
FROM crm.accounts
WHERE code IS NOT NULL
GROUP BY company_id, normalize(casefold(normalize(code) COLLATE "pg_unicode_fast"))
HAVING count(*) > 1;

-- Longer than 30 characters in NFC
SELECT company_id, id FROM crm.accounts WHERE char_length(normalize(code)) > 30;

-- Codes that the migration will rewrite to NFC
SELECT company_id, id FROM crm.accounts WHERE code IS NOT NFC NORMALIZED;
```

1. Decide with the customer which account keeps the code.
2. Give every other account of the group another code, or none. M1 has no screen or endpoint to edit an account, so this is done in SQL, one account at a time. The statement below changes exactly one account of the named company, or nothing:

   ```sql
   BEGIN;
   DO $$
   DECLARE
       changed bigint;
   BEGIN
       UPDATE crm.accounts
       SET code = 'NEW-CODE', updated_at = now(), updated_by = NULL   -- code = NULL to empty it
       WHERE company_id = '<company id>' AND id = '<account id>';
       GET DIAGNOSTICS changed = ROW_COUNT;
       IF changed <> 1 THEN
           RAISE EXCEPTION 'Expected 1 account, found %: nothing was changed.', changed;
       END IF;
   END
   $$;
   COMMIT;
   ```

   The application does not audit this change. **Before any real customer data is corrected this way**, a named person approves each correction, and a record is kept with the actor, the time, the company id, the account id, the reason and the approver.
3. For an account that comes from the ERP (`source = 'erp'`), correct the code in the ERP too. Otherwise the next change of that customer is dead-lettered as `conflict:code`.
4. Run `db migrate` again.

## Results

2026-12-26, code at 3b968a9.

| Check | Result |
|---|---|
| `dotnet build AliasBusinessSuite.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | exit 0 |
| Full `dotnet test --solution AliasBusinessSuite.slnx -c Release --no-build` | exit 0: 1399 total, 1399 passed, 0 skipped |
| Semgrep 1.185.0 on `src/crm`, `src/core`, `tests`: `p/csharp` and `.semgrep/alias.yml` | 0 findings, 0 errors |

QA's tests were not changed in this first round (round 1 made some of them stricter). Added: the errors name the accounts and no code; a code that is too long in NFC stops the migration; the rewrite and the rollback; a decomposed search; the unique index answers the code search (query plan); `ToNfc`.

Not run: `scripts/ci.sh` as a whole, gitleaks, Trivy, the other registry packs, `pnpm` (no web change). Not tested: `pg_upgrade` between major versions (only the `SET EXPRESSION` statement was run), a server older than 18, a database that is not UTF-8.

### Fix round 1 (2026-12-26, branch `m1/d40-fix1`)

A long run of combining marks made NFC slow: the cost grows with the square of its length. One code point has at most 4 code points in its canonical decomposition (a test checks all of Unicode), so a text longer than 4 × the limit can never fit and is no longer normalised. The same bound applies to codes (API and ERP port) and to the search, the only callers of `ToNfc`.

`AccountRules.NormalizeCode` on U+0301 and U+0316 alternating, Release, median of 7 on a development machine:

| Marks | Before | After |
|---|---|---|
| 7,500 | 47 ms | 0.07 ms |
| 15,000 | 225 ms | 0.07 ms |
| 30,000 | 709 ms | 0.12 ms |

Actual results: Release build 0 warnings and 0 errors; `dotnet format --verify-no-changes` exit 0; `Alias.Core.Tests` 282/282; `Alias.Crm.Tests` 246/246; targeted integration tests (account codes, account reads, validation, format characters, search normalisation) 201/201; Semgrep `p/csharp` and `alias.yml` on the changed folders, 0 findings. The correction statement above was run in a disposable container: it changes one account, and nothing when the company does not match. The full suite was not run again for this round. The 30 s timeout is the documented Npgsql default; it was not triggered in a test.

## Limits

- The host must run with ICU. With `InvariantGlobalization`, .NET leaves text un-normalised without an error (checked: `e` + U+0301 stays 2 characters). Uniqueness would still hold, because the database normalises too, but codes would be stored as sent.
- .NET and PostgreSQL each have their own Unicode version. They can differ only for characters added in the newer one.
- When an ERP record and another write take the same code at the same moment, the unique index decides, and the dead letter says `constraint:ux_accounts_company_id_code` instead of `conflict:code`. Both mean that the code is taken.
- An ERP record that sends a decomposed code for an account already stored in NFC is no longer a change.

## Backlog

- `ILIKE` in the search depends on the locale of the database: in a `C` database `é` does not find `É`. Existing behaviour, unchanged.
- The web form counts the length of a code as typed, not in NFC. A decomposed code of 16 to 30 letters can be refused in the browser although the API accepts it.
- Names and cities are not put in NFC.
- Deployment image: keep ICU, and add a start-up check for invariant globalization.
- `db migrate` shows a data error as an unhandled exception with a stack trace. A plain message would be easier to read.
- `dotnet-ef` is 10.0.15 while the runtime is 10.0.16 (warning only).
- Codes: refuse default-ignorable characters, noncharacters and non-ASCII spaces. Today only control and format characters, U+2028 and U+2029 are refused.
- `SyncRunner.RecordProblem`: a length limit per value, **before the first real ERP adapter**.
- ERP race: report `conflict:code` there too, with a test.
- `db migrate`: a command timeout made for migrations, instead of the 30 s default.

## Final results (lead, cf2ffab)
- Release build and `dotnet format --verify-no-changes`: clean. Full .NET suite: 1409 of 1409 pass, 0 skipped.
- Semgrep `p/csharp`: 0 errors, 0 findings. gitleaks on the branch's commits: no leaks.
- Reviews: security APPROVE (4675922); code APPROVE after fix round 1 (cf2ffab).
- Not run: `scripts/ci.sh` as a whole, Trivy, web tests (no change in `web/`).
