# M1 · T09c handover — Playwright end-to-end suites

- Date: 2026-12-27 · Branch: `m1/09c-e2e`, on top of `m1/09a-demo-package`. Agent: `qa`.
- Tests and test tools only; `devops` added the CI gate. No product code, no change to `deploy/` or `tools/`. Synthetic data only.

## Result
**64 of 64 pass (60 tests, 4 saved sessions).** No retries, no expected failures. AT-M1-12 and the Playwright part of AT-M1-13 are met. The first runs in the table had 62 tests, one of them the then open defect E2E-1, which is fixed since #34.

| Run (Windows 11, Docker 29.9.3) | Tests | Total time |
|---|---|---|
| `pnpm e2e`, 4 workers, three runs | 62 passed each | 2 min 52 s, 2 min 56 s, 3 min 5 s |
| `CI=1 pnpm e2e`, 2 workers, while lint and scans ran | 62 passed | 4 min 57 s |
| Main path in Firefox and in WebKit, 6 times each, one at a time | 12 passed | 3 min |
| Linux: Ubuntu 24.04 container, Node.js 24.14.0, 4 CPUs, `CI=1`, 2 workers, after the WebKit fix | 62 passed | 7 min 34 s, and 3 min 17 s before it for the packages and browsers |
| Windows, 4 workers, after the WebKit fix | 62 passed | 3 min 27 s |
| Windows, 4 workers, after review round 1 (on #33 and #34) | 64 passed | 3 min 32 s |

The times include the image build with a filled Docker cache, start and removal: about 20 to 30 s on Windows with little else running.

The first Linux run, by `devops`, had 1 failure: WebKit on Linux writes `401 (Unauthorized)` in the console, on Windows `401 ()`. The tests now accept exactly these two texts, only in WebKit and only for an announced 401 at the announced address.

## Commands
| Command | What it does |
|---|---|
| `pnpm e2e` | Starts a disposable stack, runs everything, removes the stack. Playwright arguments go at the end, for example `pnpm e2e --project=chromium -g "offline"` |
| `pnpm e2e:screens` | Makes the screenshots for approval |
| `pnpm e2e:clean` | Removes what a killed run left. The next run does this too |

`--repeat-each` needs `--workers 1`: repeated tests share a user, and a sign-out ends all sessions of that user.

## How the host is started
`tests/e2e/run.mjs` uses the demo's compose file with a small addition (`compose.e2e.yml`): own project `alias-crm-e2e`, own images and volumes, a free port. Reasons: it tests the image that is delivered, over HTTPS, with PostgreSQL 18 and the three database roles, and it needs no new code to start a host. The .NET test host has no HTTPS port for a browser.

- Before it starts anything, the script reads the merged configuration and stops if a project, volume, network or image name is not its own. The demo's volumes cannot be reached.
- **Clean-up tested:** after success, after failed tests, after Ctrl+C (during the image build and during the tests), and after a killed process followed by `pnpm e2e:clean`. Nothing was left. Ctrl+C while the containers are being created was not tested.
- **Extra data** (`fixture.sql`, written directly into the disposable database): 13 users who may sign out, one user of an empty company, and that company, "Mirage Démo SARL".
- **Secrets:** the password is new for each run and is only in the memory of the processes. Saved sessions are in `tests/e2e/.auth` (git-ignored) and are deleted at the end. Traces start after the sign-in and record no requests. There is no HTML report, because it stores typed text. After each run the script searches the results, also inside the traces, for the password, every other secret of the stack and the saved sessions, deletes a file that contains one, and fails. It also finds every session cookie and every token of the host by its form, whatever the value. **The live output of Playwright and `psql` goes through the same filter** and shows `***` in place of a secret; in GitHub Actions the password is also masked. Tested with a test that prints the password and session cookies in five forms and fails. If the stack does not start, the logs of its containers are kept under the same rule (`host.log`). Tested with a test that fails on purpose: Playwright had written the password into `error-context.md`, and the file was deleted.
- **A run is not green by accident:** without arguments, every browser project must have run at least one test, and a `test.only` fails. A stack that cannot be removed gives a non-zero exit code, also for `pnpm e2e:clean`. If the saved sessions cannot be read, the stack is still removed, the run fails and nothing is uploaded. Each was tested by breaking it on purpose.

## Coverage
| Acceptance test | Tests | Status |
|---|---|---|
| AT-M1-12 full path: French first, sign in, list, change company, search, open, create, find the new account, sign out, back | `main path, <fr, en, ar>, <1440, 768, 390> px`: 9 in Chromium, 1 in Firefox (fr, 1440), 1 in WebKit (ar, 390) | 11 pass |
| AT-M1-12 keyboard only, with visible focus, focus kept in the sheet and returned after closing | `keyboard only`: fr 1440, ar 390 | 2 pass |
| AT-M1-12 right to left in Arabic | in the main path: `dir`, navigation at the right, sheet at the left | pass |
| AT-M1-12 axe, 0 serious or critical | sign-in, list, record, create (main path); company, language, user and navigation menus, form errors, unknown page (`axe on …`), each in 3 languages and 3 widths; every state of AT-M1-13 except "unreachable server" | 18 more, pass |
| AT-M1-12 refused sign-in | `a wrong password gets the general message, and no access` | 1 pass |
| AT-M1-13 loading, server error and retry, unreachable server and retry, offline banner, search without a result, empty list, permission denied (list and direct address) | fr 1440, en 768, ar 390 | 21 pass |
| AT-M1-13 create button stays in place while the list loads (E2E-1, fixed) | 390 px | 1 pass |
| AT-M1-06 through the interface | `after a switch, no account of the other company`: the switch, back through the whole history, by address, reload. `during a switch, no account of the other company`: with the full list of Atlas on the screen, and with an answer for Atlas that arrives after the switch. `the address of a foreign account looks like an unknown one`: also none of the 42 account names of Atlas. Each at 1440 and 390 px | 6 pass |

The other 4 tests save the sessions. Only the loading, error and unreachable-server tests intercept requests; the offline tests switch the browser offline. The empty list and the refusals come from the real host.

**The company switch is watched from before the click.** After every change of the page, before the browser paints, the test compares the page with the names of the 42 accounts of Atlas: none may be there once the header names Oasis. Every request after the click must be for Oasis. **Proven with two temporary product changes** (not committed), in an image built for each:

| Product change | `during a switch` | The tests before review round 1 |
|---|---|---|
| The old list stays for 30 ms after the switch | fails at both widths, names the 25 accounts | pass |
| A late answer for the old company is shown | fails at both widths | pass |

**Browser console:** every test fails on an unexpected error or warning. A test names the failed requests it causes. The only other message allowed is the scroll-lock CSP message, with its exact text. In Chromium and Firefox the hash in the message must also be the hash of that style; WebKit gives no hash, so there the number of messages is compared. **Checked with temporary tests in Chromium and WebKit, on Windows and Linux:** a `console.error`, a 401 that was not announced, a 401 at another address, and 403, 404 or 500 in place of the 401 all fail the test.

## Product defects and observations
| Id | Severity | Finding |
|---|---|---|
| E2E-1 | Low, **fixed in #34** | On a phone, "Nouveau compte" jumped by 22 px at each load of the list, because the line with the number of accounts disappeared. A tap at that moment missed the button. The test in `states.spec.ts` now passes without a mark |
| E2E-2 | Low | The text of the empty list invites the user to start an ERP synchronisation (`accounts.empty.text`). M1 has no screen for it, and a SalesRep may not start one |
| E2E-3 | Info | The space kept for the scrollbar (`base.css:23`) shows as a light strip of 15 px at the right of the dark header on short pages, and beside the dimmed page when a sheet is open. Described in T09b; now visible in the screenshots, for the owner's opinion |
| E2E-4 | Info | The search needs the accents: `cedre` finds nothing, `cèdre` and `CÈDRE` find the account. The fake server does the same |
| E2E-5 | Info | In WebKit, closing a record that was opened with a mouse click does not put the focus back on the link, because WebKit does not focus a clicked link. The test skips this one check there |

No company isolation, permission, session or CSP defect was found.

## Fake server compared with the real host
Requests sent to the real host on 2026-12-27; the fake server was read, not run.

| Case | Fake server | Real host |
|---|---|---|
| Code that differs only by case | accepted | 409 `duplicate-code` (D-40) |
| Replayed create | header `Idempotent-Replayed` | no such header |
| Search over 100 characters | empty list | 400 `validation.max_length` |
| `page` = 2^31 | empty list | 400 `validation.page` |
| Detail id that is not a GUID | 404 | 403 |
| Sign-out | ends the only session | ends every session of the user |
| Dates | `Z`, milliseconds | `+00:00`, microseconds |
| Data | 28 and 1 accounts; `multi.company` is ReadOnly in Oasis | 42 and 2 accounts; SalesManager in Oasis |

Not a difference: both accept any `Idempotency-Key` of 1 to 200 visible ASCII characters. A UUID is not required (an earlier version of this table was wrong).

Fixed since T09a: lower-case country code, forbidden characters. From the T09a list and not sent again: user without a company, sign-in limit, spaces around the e-mail address, order of the list.

## Proposal for the CI gate `e2e` (for `devops`)
**Implemented on 2026-12-27** as the 20th gate, with small changes: see docs/runbooks/DEV-SETUP.md §3.

**Known open points of the gate (Low or Info):** a stale lock whose process number is in use again blocks new runs, also `pnpm e2e:clean` (delete `alias-crm-e2e.lock` in the temporary folder); the name check compares only the prefix; `run.mjs` reads the secrets by their format in `tools/Alias.DemoSetup/DemoSecrets.cs` and fails if that changes; the workflow itself has not run on GitHub yet.

- **Gate:** `pnpm run e2e`, after `pnpm install --frozen-lockfile`, and only if Docker runs; otherwise FAIL (NOT RUN), like the scanners. It does not need the .NET or web build gates: the image builds both. The same in `ci.sh` and `ci.ps1`.
- **Browsers:** `run.mjs` downloads the pinned browsers when they are missing. On the Ubuntu runner, a step before the gates must add the system libraries: `pnpm --filter @alias/e2e exec playwright install --with-deps --only-shell chromium firefox webkit`.
- **Cache:** none at first. Playwright advises against caching browsers, because a restore takes about as long as the download.
- **Time:** not measured on a runner. Here 5 min with 2 workers and a filled cache; the image build without a cache took 2 min 11 s in T09a2, plus the downloads. Plan about 10 minutes and raise `timeout-minutes` from 30 to 45, then set it from the first real run.
- **Artifacts:** on failure only, upload `tests/e2e/test-results`, kept for a few days. The script has already removed files with secrets.
- Add `tests/e2e/run.mjs`, `compose.e2e.yml` and `playwright.config.ts` to the list of gate files in the workflow.
- **Limit to respect:** 20 sign-ins per minute from one address. A full run uses 18 in total (see `sessions.setup.ts`) on a host that is new for each run, so the unchanged suite cannot reach the limit, however fast it is. Most in 60 s, measured: 16 with 4 workers on Windows, 10 with 2 workers on Linux. Each of the 18 is needed: 14 test the sign-in, 4 save the session of a different user. More tests that sign in need another solution first.

## Screenshots for approval
`tests/e2e/test-results/screens/` in this worktree (git-ignored), 54 files named `<language>-<width>-<screen>.png`: fr at 1440, 768 and 390 px, en at 1440, ar at 1440 and 390. Screens: `1-sign-in`, `2-list`, `3-company-menu`, `4-record`, `5-create`, `6-create-error`, `7-error-offline`, `8-empty`, `9-denied`.

## Changes outside `tests/e2e`
`package.json` (3 commands), `pnpm-workspace.yaml` and `pnpm-lock.yaml` (the 4 new packages), `.prettierignore` (`tests/e2e` is formatted), `docs/DEPENDENCIES.md` §7.15. The image still builds with the changed lock file.

## Checks
`format:check`, `pnpm -r lint` and `pnpm -r typecheck`: exit 0. On the new files: gitleaks no leaks, Semgrep (ALIAS rules, `p/typescript`, `p/secrets`) 0 findings. Trivy on the npm lock file: 0 vulnerabilities HIGH or CRITICAL, 0 refused licences. After the last full run, only the clean-up of old results in `run.mjs` changed; it was checked with the screenshots and one test.

## Not covered
- macOS and the real GitHub runner. Linux was tested in a container only (see Result); the changes of review round 1 ran on Windows only.
- **axe in Firefox:** Playwright's Firefox 159 crashes after an axe run on the sign-in page, every time. Without axe it is stable.
- Real phones, real Safari, touch, a screen reader, 200 % text (T09b), hover states, dark mode.
- An expired session while working and the "too many attempts" message: unit tests only. The ERP sync and the audit trail have no screen.
- From the T07a list: the table's tab stop and end fade when it scrolls sideways.
- Axe findings below "serious" are not reported by the tests. Results that axe calls "incomplete" (it cannot decide, for example the contrast over a picture) are not counted either: they need a person.
- The .NET suite and `scripts/ci.sh` were not run.
