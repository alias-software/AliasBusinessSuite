# M1 · T09d handover: display fixes and fake server

- Date: 2026-12-27 · Branch: `m1/09d-ui-polish` on abff781. **Committed locally, not pushed.** Agent: `frontend-ui`.
- `web/`, `docs/design/TOKENS.md`, `T09b-handover.md` (scroll lock) and this file. No new dependency, screen or API change.

## What changed

| Item | Change |
|---|---|
| E2E-1 | The count line keeps its place while the count is unknown, invisible and silent. "New account" no longer moves. `.fail` can go from the test in `states.spec.ts`. |
| E2E-2 | The empty list only suggests creating an account. A role that may not create keeps its own text. |
| E2E-3 | No strip beside the header or an open sheet. The space of the scrollbar is kept only while a sheet is open (`PageScrollLock`; `TOKENS.md`, "Page scroll lock"). |
| List height | The list keeps its height while it loads (`useSteadyHeight`), so the scrollbar does not go and come back at each load. |
| F-1 | At a page change the focus goes to the list instead of the page body, also when the load fails and after "Try again". The next Tab reaches the first row. The page is announced once, through the app's announcer. |
| F-2 | The address changes before the scroll to the top, and a list seen before gets its own height back while it loads. "Back" returns to the old position. |
| F-6 | Tests for the classes of the header, offline banner and toast region, for a second sheet, and for one sheet replacing another. |
| Fake server | Follows the host: codes that differ by case, key format, no `Idempotent-Replayed`, search and page limits, ids that are not GUIDs, dates, `multi.company` role, only successes kept for a key. |

**Correction to the T09c table:** the host does not require a UUID as `Idempotency-Key`. It accepts 1 to 200 visible ASCII characters (`IdempotencyEndpointExtensions.TryReadKey`), and so does the fake server.

## Focus on the accounts page
What happens when the element with the focus goes away. Checked in Chromium, WebKit and Firefox (fr and ar, 1440 and 390 px), or by a unit test only where marked.

| Case | Focus goes to | State |
|---|---|---|
| "Clear the search" on an empty result | search field | fixed |
| Page change; retry of the list | the list | fixed (F-1; retry: unit test) |
| Sheet closed, its row or button is gone | the page's content (`<main>`) | fixed |
| Sheet opened by its address, then closed | the page's content | fixed |
| "Back to accounts" after a refused create | the page's content | fixed (unit test) |
| Sheet closed, its row is there | the row's link | already right |
| Company switch | the company button | already right |
| Retry inside a record's sheet | stays in the sheet | already right (unit test) |

Not checked: the same kind of button on other views ("Page not found", retry at start-up).

## Results
Final code, from the worktree root:

| Check | Result |
|---|---|
| `pnpm run format:check`, `pnpm -r lint`, `pnpm -r typecheck`, `pnpm -r build` | exit 0 each; `check-dist` PASS |
| `pnpm -r --no-bail test` | exit 0, **963 passed** (api-client 355, eslint-plugin 116, i18n 43, ui 269, crm 180); **950 before the fix round** |

Browser checks: production build of the fake-API page with the host's CSP, fr and ar, 1440, 768 and 390 px.

| Check | Chromium | WebKit | Firefox |
|---|---|---|---|
| Opening and closing the sheet and each header control, positions compared at every frame (56) | 56, scrollbar 15 px | 52, scrollbar 15 px by a test style | 56, **no classic scrollbar** |
| Page change by mouse and keyboard: focus, next Tab, "Back" (12) | 12 | 12; Tab goes to the buttons, because WebKit skips links by default | 12 |

The first row was run before fix round 1, which does not change the scroll lock, and again after it in Chromium (56). "Nouveau compte" does not move at 1440, 768, 390 and 320 px, at normal and 200 % text (fr, en, ar), except once in English at 320 px and 200 %, where the count of the first load wraps to two lines.

## Limits
- **WebKit with a classic scrollbar, at 768 px:** opening a sheet switches from the phone to the tablet layout. WebKit seems to leave the scrollbar out of its width rules, so windows up to about 15 px above any breakpoint are probably affected.
- **Firefox with a classic scrollbar: not verified.** Playwright hides it.
- **F-3 (accepted):** with a classic scrollbar, the first load of a short list moves the page sideways once, when the scrollbar goes. The same happens when a search shortens a long list.
- **F-5 (nit, accepted):** the measured width of the scrollbar is not updated when the window is resized or zoomed while a sheet is open. Closing the sheet clears it.
- **F-7 (info, accepted):** WebKit with a classic scrollbar switches layout within one bar's width of the 768 px breakpoint when a sheet opens. Nothing is lost.
- A scrollbar on the left side is covered by unit tests only. None of the browsers showed one in Arabic.
- Fake server, left out: sign-out ending all sessions (it has one), 42 + 2 accounts, GUIDs without hyphens, sign-in limit, PostgreSQL's exact case folding (approximated).
- Not run: the Playwright suite, the real host, .NET tests, `scripts/ci.sh`, real Safari, a phone, a screen reader.
- Native review: the new Arabic sentence `accounts.empty.text`.

## Review and backlog
Code review at 3ef67ff: APPROVE WITH NITS. Re-review at c28be21: **APPROVE WITH NITS**, F-1 closed. Left for later:
- **R3-1 (Low):** a sheet's opener that still exists but is hidden (tablet rotated, window widened) or disabled: focus falls to `<body>` when the sheet closes. Fix in `Drawer.tsx`: if the opener did not take the focus, focus the page's content.
- **R3-2 (Nit):** a Ctrl-click on "Retour aux comptes clients" also moves the focus in the page that stays.
- **R3-3 (Nit):** a page can be announced again after a search is cleared.
- **R3-4 (Info), both existed before:** focus on a row link is lost with the browser's Back or Forward between list pages, and after the first create when the sheet was closed while the request ran.
