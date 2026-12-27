# M1 · T09b handover: web backlog

- Date: 2026-12-26 · Branch: `m1/09b-web-backlog` rebased by the lead onto `main` 76e5e05 (with D-40). Agent: `frontend-ui`.
- Only `web/`, `docs/design/TOKENS.md` and this file changed. No new dependency, screen, API contract, `openapi/`, .NET or CI change.

## Items

| # | Item | State |
|---|---|---|
| 1 | Direction of user data | Done |
| 2 | Four translations, fr/en/ar | Done; the Arabic needs a native review (below) |
| 3 | D-39 character rules in the form | Done |
| 4 | Company menu margin (N5-a) | Done, for the three header menus |
| 5 | Text at 200 %, and 320 px | Done |
| 6 | T08 nits still open | N5-a, the direction remark and D4 are items 4, 1 and 5. The others are listed below |

### 1. Direction of user data
- A value shown on its own is in `<bdi>`: company and user names, city, drawer title. The page text is then the exact value, also when copied.
- A value inside a translated sentence goes through `isolateText` (`@alias/i18n`): U+2068 value U+2069. The translation stays one string. Embeddings, overrides and isolates in the value are removed, and control characters become a space, so the value cannot end the isolation. Used in the toasts, the empty search, the permission messages, "city, country" and one tooltip.
- Accessible names are not isolated: nothing is drawn there, and "label in name" (WCAG 2.5.3) keeps matching.
- Names stay at the start edge of the page, so an Arabic name in the French menu starts where the others start. When such a name wraps, its lines are aligned to their own right edge, inside its box. A name that is too long is cut at its own end; before, an Arabic name in French lost its first words.
- The name, city and search fields take the direction of the typed text. An empty field follows the page. The code field is left-to-right, as in the record.
- **T09c:** a text locator for one of these sentences must include the two isolate characters, or use a regular expression.

### 2. Translations
- `validation.invalid_characters` shows on its field. When no form field can show them, the four keys explain the failure in place of "some values are not valid" (`requestMessageKey` in `messages.ts`, used by `problemMessageKey`). All other problems are still mapped by slug only.
- **Arabic for native review.** The brief says the project already marks such texts; I found no marker in the repository, so they are listed here: `common.json`, `validation.page`, `validation.invalidCharacters`, `validation.malformedBody`, `validation.idempotencyKey` (the last two reworded in fix round 1); `crm.json`, `accounts.search.refused`.
- `validation.page_size` and `validation.object_id` still give the generic text (not in the brief).

### 3. Character rules
- `unicode-text.ts` and `account-rules.ts` follow `UnicodeText.cs` and `AccountRules.cs`: same normalisation, order, code-point lengths and .NET white space. One exception since D-40: the server puts a code in NFC before it counts 30 characters, the form does not yet (R2-1).
- `account-characters.test.ts` reads the characters and names from `AccountFormatCharacterTests.cs`. A case added there runs in the web tests too, and a renamed list fails them. Which list applies to which field, and the character cases of `AccountRulesTests.cs`, are copied by hand.
- The country is now normalised as on the server: `ma` becomes `MA`, blank becomes the default. Two web tests that expected a refusal changed.
- Limit: the categories come from the browser's Unicode version. A format character newer than the browser is refused by the server only.
- The fake server uses the same normalisation, and refuses these characters in the search.

### 4. Menu margin
`collisionPadding` of 12 px, the padding of the header.

### 5. Large text and 320 px
- The header controls take a second row when the brand would be too narrow. Buttons wrap instead of leaving the screen. A side sheet that is too short scrolls as a whole; before, its fields could not be reached.
- New breakpoint `2xs` (16rem), reached only with large text: the decorative monogram of the sheet is hidden, paddings are smaller. Badges wrap at every width since fix round 1.
- Phone cards show the full account name and city, wrapped, at every text size. This is a small visible change.
- Limit: at 200 % on a 320 px screen, the placeholder of the search is cut. Its accessible label is complete.

### 6. Left open
- Owner: company initials on a phone (two companies can look alike), and "EH" in the country list.
- T09c: the Playwright follow-ups of T07a (table tab stop, end fade).
- Moderate axe finding `region` on the sign-in page (best practice, not serious).

- **CR-9, backlog:** when the server refuses a field the form shows and one it does not know, only the first is explained.

## Fix round 1

| Point | Change |
|---|---|
| CR-1 | The search field has room on both sides, so its icon is clear of the text in either direction. The clear button works. |
| CR-2 | One test covers the margin of the three header menus. |
| CR-3 | Badges wrap at every width; in a table they stay on one line. The earlier limit at 320 and 390 px is gone. |
| CR-4 | A refused idempotency key is replaced, so a retry works without a reload. If an earlier request with the same key had an unclear outcome (network, server error, unreadable answer), the key is kept, because that request may have created the account. Both messages are reworded. |
| CR-5 | A refused search is named, and the field is marked invalid. A `?page=` above the server's integer range is page 1. |
| CR-6 | `TOKENS.md` describes the header rows, `2xs` and the new tokens. |
| CR-7 | Minimum counts for the names read from the .NET tests. |
| CR-8 | Sentence about wrapped names corrected (item 1). |
| Search length | Over 100 code points (NFC, trimmed), a message shows at the field and nothing is sent, also with Enter. The list stays. A too-long `?search=` address shows the full list and the same message. |
| Scroll lock | `base.css` has a static rule for `body[data-scroll-locked]`. `scrollbar-gutter: stable` on `html` kept the space of the scrollbar; **replaced in T09d**. The CSP is unchanged. |

The pale strip this left on short pages and behind an open sheet (E2E-3) is gone with T09d: `scrollbar-gutter` is no longer used. See `T09d-handover.md`.

## Results
Final code, from the worktree root:

| Check | Result |
|---|---|
| `pnpm run format:check`, `pnpm -r lint`, `pnpm -r typecheck`, `pnpm -r build` | exit 0 each; `check-dist` PASS |
| `pnpm -r --no-bail test` | exit 0, **932 passed** (api-client 342, eslint-plugin 116, i18n 43, ui 264, crm 167); 694 before T09b |

The first run of the full lint failed on one regular expression in `bidi.ts` (`no-control-regex`). It is fixed in `0e9b255`, so the T09b commits before it do not pass lint on their own.

### Real browser, first round
Chromium (Playwright 1.64.1 from the npx cache, not a project dependency), fake API, synthetic data. fr, en and ar; sign-in, list, the three menus, create with an error, record, empty search.

| Text size | Sizes | Result |
|---|---|---|
| Normal | 320 × 200, 320 × 568, 390, 768, 1440 px | 165 checks, no finding |
| Browser setting at 200 % | 320, 390, 768, 1440 px | 132 checks, no finding (51 failed before the fix) |
| Root font size at 200 % by a style | 320, 390, 768, 1440 px | 73 without finding, 35 with cut badges only (75 failed before) |

- A check looks for page overflow, controls outside the screen, covered, overlapping or under 44 px in the header, cut text, and the menu margin. It accepts text cut by design only where the table scrolls.
- axe-core on the list and the create sheet: no violation in the normal and 200 % runs that finished.
- Keyboard at 768 px, and at 320 px with 200 %: every field and button of the create sheet is reached and in view; the refused character is shown and focused; the create succeeds with an Arabic name.
- Two normal runs were interrupted by the test tool (a dropped connection, then a crashed page while the machine was busy). The missing part was run again and passed.
- After these runs, two things changed: the toast (seen again at 320 and 768 px) and the regular expression above (unit tests only).
- Screenshots: `web/apps/crm/test-results/t09b/` (git-ignored).

### Real browser, fix round 1
Chromium, fake API, fr and ar. The runs of the first round were not repeated.
- Search at 320 and 1440 px with Latin, Arabic and mixed text: 16 of 16 correct (icon clear of the text, clear button works). Refused search and too-long search: message shown, no overflow.
- Badges: none cut in 12 runs (320 and 390 px with a 200 % root font size, 768 px with both, 320 and 1440 px normal).
- Scroll lock at 390 and 1440 px, on a production build with the host's CSP header set by the test: without the rule, dragging the scrollbar scrolls the page behind the sheet; with it, the page stays at 0 and the header, content and search field do not move. The same holds without the CSP. The page scrolls again after closing.

### Not verified
The refused idempotency key in a browser (unit tests only). Firefox, Safari, a real phone and a screen reader; the real host; the .NET side (no .NET test was run, as asked); `scripts/ci.sh`.

## Re-review and backlog
Code re-review at ee0ea0b: **APPROVE WITH NITS**, CR-1 and CR-2 closed, no sequence found that creates a duplicate account. Backlog:
- R2-1 (Low): put the code in NFC in `normalizeAccountDraft` before its length is checked, with a test.
- R2-2 (Nit): `?search=<too long>&page=99` loses the message, because the redirect drops the search.
- R2-3 (Nit): skip NFC above 400 code points in `accountSearchError`, as the server does.
