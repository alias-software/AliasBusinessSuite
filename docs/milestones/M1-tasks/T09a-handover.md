# M1 · T09a step 1 handover — the CRM host serves the web app

- Date: 2026-12-26 · Branch: `m1/09a-host-demo` rebased by the lead onto `main` 76e5e05 (with D-40). Agent: `backend`.
- Step 2 (image, compose file, demo runbook) is for `devops`: see "Notes for devops".
- No migration, no new package, nothing changed in `web/`, `.claude/` or `scripts/`. Synthetic data only.

## Result
The built web app and the API work together on one origin. The whole path (sign in, company choice, list, search, create, detail, denied, sign out) passed in Chromium, Firefox and WebKit **over `https://localhost`**. Over `http://localhost` it does not: see "Sign-in on localhost".

## What was built
1. **Static files** (`src/core/Alias.Core.AspNetCore/Web`). `Alias:WebApp:Path` names the build folder. The host reads the servable files into memory during the start-up check; a request looks up a name and never reaches the disk. Later changes to the folder have no effect.
   - Served: `/`, `/favicon.svg`, and files directly in `/assets` with the extensions js, css, woff2, svg, png.
   - Not served: source maps, dot files, subfolders, other types. A new file at the root of `web/apps/crm/public` needs a line in `WebAppExtensions`.
   - Hashed names: `public, max-age=31536000, immutable`. The favicon and names without a hash: `no-cache` with an ETag. Everything else, and every answer with status 400 or above: `no-store`.
2. **Client routes.** A GET or HEAD that matches no endpoint gets the entry page, unless it is below `/api`, `/assets` or `/health`, or contains a dot, a backslash or an empty segment. This is a step after routing, not a catch-all route, because a catch-all would take part in the matching of every API path.
3. **Before authentication.** Pages and static files never read the session or the database.
4. **Security headers** (`Security/SecurityHeaders.cs`) on every response that reaches the pipeline, including refused host names and errors. The `Server` header is off.
5. **Without a build** the API works and page paths answer 404 `not-found`, "The web application is not installed on this server." A configured path that is missing, has no `index.html`, refers to no script in `/assets` (the source folder instead of `dist`), lacks a file the page refers to, or contains a link among the served entries refuses the start and names the setting.

The new anonymous endpoints are GET and HEAD of `/`, `/favicon.svg` and `/assets/{file}`. A new AT-M1-02 test compares the anonymous endpoints of the **whole** host with an exact list. The existing `/api/v1` check is unchanged.

## Headers and exceptions
| Header | Value |
|---|---|
| CSP, entry page | `default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'` |
| CSP, everything else | `default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'` |
| Others | `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Cross-Origin-Opener-Policy` and `Cross-Origin-Resource-Policy: same-origin` |

**No CSP exception was needed.** React and Radix set styles through the DOM, which CSP allows. Follow-up S2 of T07a: the only blocked item is the `<style>` element of the Radix scroll lock. Its text contains the scrollbar width, so a fixed hash cannot work.
- Measured in Chromium with the create drawer open and visible scrollbars: the page behind still does not move with the wheel or the End key. The page scrollbar stays visible and can be dragged.
- Each opening of a drawer writes a CSP message in the browser console. T09c must allow that message or wait for the web fix.

HSTS is not sent. It belongs to real hosting (D-07).

## Sign-in on localhost
Measured with Playwright builds of Chromium 156, Firefox 159 and WebKit 27.2 on Windows. Cookies are unchanged (`__Host-`, `Secure`, `HttpOnly`, `SameSite=Strict`).

| | Chromium | Firefox | WebKit |
|---|---|---|---|
| `https://localhost` | everything works | everything works | everything works |
| `http://localhost`: sign-in, list, search | works | works | **fails**: the session cookie is not sent back |
| `http://localhost`: create, **sign-out** | **fails**, 500 | **fails**, 500 | not reached |

The 500 comes from ASP.NET Core: with `SecurePolicy = Always`, antiforgery refuses to issue a token on a request that is not HTTPS. The integration tests did not show it because they set the scheme to https.

**Decision of the lead: the demo uses HTTPS on localhost.** The antiforgery check and the cookies stay as they are.

The test used the ASP.NET Core development certificate already on this machine, which is not trusted there, with certificate errors ignored in the browser. Real Safari on macOS was not tested. `http://127.0.0.1` is refused with 400, because `AllowedHosts` is `localhost`.

## Integration check: real host and fake server
The compiled `api-client` ran the same scenario against both. Same results for: `me`, list and detail shape, validation errors, duplicate code, idempotent replay and key reuse, foreign account, foreign or malformed company, missing antiforgery token, read-only denial, lockout.

| Case | Fake | Real host | Effect |
|---|---|---|---|
| Plain HTTP | not modelled | 500 on the antiforgery token | see above |
| User without a company | signs in, "no company" screen | generic 401 at sign-in | that screen cannot be reached by signing in |
| Sign-in limit per address | none | 429 with `Retry-After` after 20 attempts in 1 minute | T09c must reuse sessions |
| Search over 100 characters | empty list | 400 `validation.max_length` | web defect 1 |
| `page` = 2^31 | empty list | 400 `validation.page` | web defect 2 |
| Control and format characters | accepted in names | 400 `validation.invalid_characters` | already T09b items 2 and 3 |
| Lower-case country code | 400 | accepted | none, the form sends upper case |
| Detail id that is not a GUID | 404 | 403 | none, the client router stops it first |
| Dates | `Z`, milliseconds | `+00:00`, microseconds | none seen |
| E-mail with spaces around it | accepted | 401 | none, the form trims |
| Order of the list | French alphabet | byte order: `Cèdre` after `Coquille`, `Écureuil` after `Zellige` | see below |
| Demo data | 28 accounts; `multi.company` is ReadOnly in Oasis | 42 + 2 accounts; SalesManager in Oasis | none |

No server-side defect was found that needed a fix, apart from the plain-HTTP question above.

**List order (open, for the lead).** Found with the larger demo data. The list sorts by name with the database's default collation, and on the PostgreSQL Alpine image that is byte order. Accented and lower-case names come after `Z`. Sorting in the user's alphabet needs a decision on the collation and on the index that serves the list, so I did not change it.

### Web defects for the lead (nothing changed in `web/`)
1. The search field has no length limit. More than 100 characters gives the error screen instead of a message at the field.
2. `?page=` with a very large number in the address gives the error screen.
3. Radix scroll lock under CSP. Suggested fix without a CSP change: a static rule for `body[data-scroll-locked]` (`overflow: hidden`) in the app's CSS. The console message stays, unless a nonce is added on both sides.
4. The fake server should follow the real host for the first six rows of the table.

## Notes for devops
- **Build:** `pnpm install --frozen-lockfile`, then `pnpm --filter @alias/crm build`. The app imports the workspace packages, so the build needs the whole `web/` workspace and the root lock file. Copy `web/apps/crm/dist` **without `*.map`**. The host never serves maps, but they do not belong in the image.
- **Setting:** `Alias__WebApp__Path=<folder>`, absolute, or relative to the content root. Files are read at start-up: a new build needs a restart. A bad path stops the host with exit code 1.
- **HTTPS is required.** Kestrel's own settings are enough: `ASPNETCORE_URLS=https://+:<port>` in the container, with `Kestrel__Certificates__Default__Path` and `KeyPath` or `Password`. I tested HTTPS with the development certificate in the Windows store, **not** with a mounted file or inside a container. Generate the certificate locally at first start and git-ignore it. Without a trust step, the browser shows a warning.
- **Host name:** the browser must use `https://localhost:<port>`. Publish on `127.0.0.1` only. In my tests `localhost` reached the host over IPv6 (`::1`); check that it also works with a port published on `127.0.0.1` only.
- **Health check:** `GET /health/live`, anonymous, no database. The request needs the host name `localhost`, otherwise 400.
- **Database steps:** `Alias.Crm.Host db provision-roles`, then `db migrate`, then `Alias.Seed`, each with only its own connection string. Database name `alias_demo_*`. This order worked in the test.
- **Seed passwords:** without `ALIAS_SEED_PASSWORD`, the seeder prints one password per user, which would end up in the container log. Set the variable from the generated secret.
- **Mock ERP:** environment `Demo`, `Connect__Adapters__Mock__Enabled=true`, and one generated value of at least 8 characters in each of these variables (no SQL needed):
  - Atlas: `ALIAS_ERP_019AD00000007000800000000000C71A_CREDENTIAL`
  - Oasis: `ALIAS_ERP_019AD00000007000800000000000C45A_CREDENTIAL`
- **Rate limit:** in a container, all browsers probably share one client address, so 20 sign-ins per minute is a limit for the whole demo.
- **ICU (from the lead):** the image must include ICU and leave `InvariantGlobalization` off. Some Alpine images turn it on, and .NET then leaves text un-normalised without an error, while D-40 stores account codes in NFC. I did not check any image.
- The host logs a warning that Data Protection keys are stored unencrypted. Expected until PP-03.

## Demo data (seeder follow-up)
| User (`@demo.alias.example`) | Atlas Démo SARL | Oasis Démo SA |
|---|---|---|
| `tenant.admin` | TenantAdmin | TenantAdmin |
| `sales.manager` | SalesManager | — |
| `sales.rep` | SalesRep | — |
| `read.only` | ReadOnly | — |
| `oasis.rep` | — | SalesRep |
| `multi.company` | SalesRep | SalesManager |

- The mock connections have fixed ids: Atlas `019ad000-0000-7000-8000-00000000c71a`, Oasis `019ad000-0000-7000-8000-00000000c45a`. `DEV-SETUP.md` §5 lists them.
- Atlas has 42 accounts (two pages before any sync, three after one, with 54), Oasis 2. 8 have Arabic names. Every name is invented and marked "(démo)" or "(تجريبي)".
- Codes are ASCII, `ATL-001` to `ATL-042`, some in lower case, some missing, unique whatever their case. The mock sync uses `MOCK-`.
- E-mail addresses use the reserved `.example` domain. **I know of no officially reserved Moroccan phone range**, so phones use the mock ERP's pattern `+212 5 00 00 …`.
- Databases accepted and the second run are unchanged. A database seeded earlier keeps its random ids: seed a new one.

## Review round 1
| Point | Change |
|---|---|
| CR-1 (AT-M1-02) | An endpoint without authorization metadata now counts as anonymous. A self-test with a bare short-circuited endpoint proves it |
| CR-2 / S-01 | The build is read once, in the start-up check, and that instance is served. The test changes the folder before the first request |
| CR-3 | A page without a script in `/assets` refuses the start |
| CR-4 | A real process with a missing folder ends with exit code 1 and names the setting |
| S-02 | Status 400 and above is always `no-store`; tested with a 412 on a hashed asset. A 304 keeps `immutable` and its ETag |
| S-03 | Headers checked on 304, 412 and 429 |
| S-04 | `index.html`, `favicon.svg`, a served asset or the `assets` folder as a link refuses the start. The configured folder itself may be a link |
| S-08 | Threat model: T3 updated, E7 and T9 added |
| CR-5 | Done by QA. Tests that expect a refused start call `CrmHost.StartRefusalAsync()`, which runs the entry point of the real `Program` as a plain call and returns the exception it throws. Before, `WebApplicationFactory` read the services from another thread and could find a host that `Program` had already disposed (`ObjectDisposedException`; it failed the CI of PR #32 once) |
| CR-6, CR-8 | Reuse limits documented in `WebAppExtensions`; summary line fixed |

**S-04 tests.** Folder links run everywhere (a junction on Windows). Windows refuses file links without administrator rights, so those 3 cases are **skipped on this machine** and run on Linux CI. I checked them on Linux with a small program outside the repository that calls the same start-up check, in the `mcr.microsoft.com/dotnet/aspnet:10.0` image: all three refused, the assets folder refused, a linked root accepted.

### Backlog
- **CR-7:** Vite can inline small images as `data:`, which the CSP blocks. None in today's build. Decide on `assetsInlineLimit` in the web build.
- **S-05:** size limit for the files read into memory.
- **S-06, S-07:** with real hosting (D-07).

## Limits
- A request that Kestrel itself refuses (malformed HTTP) gets an empty 400 without security headers. It never reaches the pipeline.
- No compression: the script is 553 kB. No effect on localhost; decide with real hosting.
- The browser check was a script outside the repository, in French at 1440 px. Languages, widths, keyboard and axe are T09c.

## Checks
Run in the worktree on 2026-12-26, with Node 24.22.3 (the repository pins 24.14.0).

| Check | Result |
|---|---|
| `dotnet restore --locked-mode` | exit 0 |
| `dotnet format --verify-no-changes` | exit 0 |
| `dotnet build -c Release` | 0 warnings, 0 errors |
| Web build with `check-dist` | PASS |
| Semgrep `p/csharp` (image 67518c174185, `--strict`) on `src tests tools` | 0 findings, 253 files |
| Semgrep ALIAS rules | 0 findings, run before the last change to `WebAppFiles.cs` |
| `Alias.Crm.IntegrationTests.Web`, first version | 64 passed, 0 failed (48 of the 64 failed before the implementation) |
| Full `dotnet test`, **before the last two changes** | 1360 total, 1359 passed, **1 failed** |

Seeder follow-up and review round 1, targeted tests only:

| Check | Result |
|---|---|
| Release build, format check | 0 warnings, 0 errors; exit 0 |
| Web, sign-in and session tests (`Web`, `Auth`) | 192 total, 189 passed, 0 failed, 3 skipped (file links on Windows) |
| Seeder, Kestrel, OpenAPI contract and liveness tests | 41 passed, 0 failed |
| Chromium walk-through with the real web build | passed |
| Semgrep `p/csharp` and ALIAS rules together, final code | 0 findings, 29 rules, 255 files |
| Before the changes | 2 seeder tests failed; of the new review tests, the missing script, the later folder change, the linked folder and the 412 failed as expected |
| Mock sync with only the two fixed credential variables | `succeeded`, 12 created |

These two changes came after that run, besides the two follow-ups above:
- The failed test was "the host refuses to start with a web build path that is not a complete build" (missing folder): `Assert.Contains() Failure`, `System.ObjectDisposedException` instead of the setting name. `WebApplicationFactory` appears to read the host after the refused start has disposed it. The test now runs the start-up validator directly. The real process was checked by hand: exit code 1, and the message names the setting. Other tests that expect a refused start through `CrmHost` use the same pattern and may fail the same way now and then.
- Semgrep reported one `unsafe-path-combine` in `WebAppFiles.cs`. The path is operator configuration, never request data. The code now opens only files found by listing the folder. The Chromium walk-through passed again after this change.

## Final results (lead, bf00194)
- Release build and format check: clean. Full .NET suite: 1483 total, 1480 passed, 0 failed, 3 skipped (the file-link cases, on Windows; they must run on Linux CI).
- Semgrep `p/csharp`: 0 errors, 0 findings. gitleaks: no leaks.
- Re-reviews: security APPROVE; code APPROVE WITH NITS.
- **RR-1 (Low), before the first Windows deployment:** the link check refuses every reparse point, and files optimised by Windows Server deduplication carry that flag. Test `LinkTarget` instead.
