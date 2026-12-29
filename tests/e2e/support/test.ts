import AxeBuilder from "@axe-core/playwright";
import { test as base, expect, type ConsoleMessage, type Page } from "@playwright/test";

export { expect };

/** The three widths of docs/UI-UX.md. */
export const viewports = {
  1440: { width: 1440, height: 900 },
  768: { width: 768, height: 1024 },
  390: { width: 390, height: 844 },
} as const;
export type Width = keyof typeof viewports;
export const widths: readonly Width[] = [1440, 768, 390];

/** Saved by specs/sessions.setup.ts. These users never sign out: that would end the session of every other test. */
export const session = (user: string) => ({ storageState: `.auth/${user}.json` });

/**
 * The one style that the Radix drawer adds and the CSP refuses (T09a "Headers and exceptions", T07a S2): the scroll lock
 * of react-remove-scroll-bar. The gap is the width of the scrollbar, 0 px in a headless browser.
 */
const scrollLockStyle =
  /^\s*\.with-scroll-bars-hidden \{\s*overflow: hidden !important;\s*padding-right: \d+px !important;\s*\}\s*body\[data-scroll-locked\] \{/;

export interface Watch {
  /** A failed request that the browser reports in its console and that this test causes on purpose. */
  expectFailedRequest(path: string, reason: string): void;
  /** Starts the trace. Tests that sign in call it afterwards, so the password is in no trace. */
  record(): Promise<void>;
}

export const test = base.extend<{ watch: Watch; signsIn: boolean }>({
  /** True for the tests that type a password. */
  signsIn: [false, { option: true }],

  watch: [
    async ({ page, context, browserName, signsIn }, provide, testInfo) => {
      const problems: ConsoleMessage[] = [];
      const errors: string[] = [];
      const allowedRequests: { path: string; reason: string }[] = [];
      const refusedStyles: string[] = [];
      page.on("console", (message) => {
        if (message.type() === "error" || message.type() === "warning") problems.push(message);
      });
      page.on("pageerror", (error) => errors.push(`Uncaught: ${error.message}`));
      await page.exposeBinding("aliasStyleAdded", (_, hash: string, text: string) => {
        if (scrollLockStyle.test(text)) refusedStyles.push(hash);
      });
      await page.addInitScript(() => {
        const report = (window as unknown as Record<string, (hash: string, text: string) => void>)[
          "aliasStyleAdded"
        ];
        new MutationObserver((records) => {
          for (const node of records.flatMap((record) => [...record.addedNodes])) {
            if (!(node instanceof HTMLStyleElement)) continue;
            const text = node.textContent;
            void crypto.subtle.digest("SHA-256", new TextEncoder().encode(text)).then((digest) => {
              report?.(btoa(String.fromCharCode(...new Uint8Array(digest))), text);
            });
          }
        }).observe(document, { childList: true, subtree: true });
      });

      const trace = { started: false };
      const record = async () => {
        // Pictures and page structure of every action, no requests: their headers hold the session cookie.
        // No pictures in WebKit: Playwright adds a style for each one, and the CSP refuses it with a message.
        await context.tracing.start({
          snapshots: { aria: true, screen: browserName !== "webkit" },
          sources: true,
        });
        trace.started = true;
      };
      if (!signsIn) await record();

      await provide({
        record,
        expectFailedRequest: (path, reason) => allowedRequests.push({ path, reason }),
      });

      let webKitRefusals = 0;
      const isAllowed = (message: ConsoleMessage) => {
        const text = message.text();
        const url = message.location().url;
        const hash = scrollLockMessages.map((pattern) => pattern.exec(text)?.[1]).find(Boolean);
        if (hash !== undefined) return refusedStyles.includes(hash);
        if (browserName === "webkit" && text === scrollLockMessageWebKit) {
          return webKitRefusals++ < refusedStyles.length;
        }
        return allowedRequests.some(
          ({ path, reason }) =>
            url.startsWith("https://localhost:") &&
            new URL(url).pathname === path &&
            (text === `Failed to load resource: ${reason}` ||
              (browserName === "webkit" &&
                reason === unauthorized &&
                text === `Failed to load resource: ${unauthorizedWebKitLinux}`)),
        );
      };
      errors.push(...problems.filter((message) => !isAllowed(message)).map((m) => m.text()));
      if (trace.started) {
        const failed = testInfo.status !== testInfo.expectedStatus || errors.length > 0;
        const path = testInfo.outputPath("trace.zip");
        await context.tracing.stop(failed ? { path } : {});
        if (failed)
          testInfo.attachments.push({ name: "trace", path, contentType: "application/zip" });
      }
      expect(errors, "unexpected messages in the browser console").toEqual([]);
    },
    { auto: true },
  ],
});

/**
 * Exact texts of the refused scroll-lock style; only the hash varies, and it must be the hash of that style. WebKit names
 * no hash: there the number of messages must not exceed the number of scroll-lock styles.
 */
const scrollLockMessages = [
  // Chromium
  /^Applying inline style violates the following Content Security Policy directive 'style-src 'self''\. Either the 'unsafe-inline' keyword, a hash \('sha256-([A-Za-z0-9+/=]+)'\), or a nonce \('nonce-\.\.\.'\) is required to enable inline execution\. The action has been blocked\.$/,
  // Firefox
  /^\[JavaScript Error: "Content-Security-Policy: The page’s settings blocked an inline style \(style-src-elem\) from being applied because it violates the following directive: “style-src 'self'”\. Consider using a hash \('sha256-([A-Za-z0-9+/=]+)', requires 'unsafe-hashes' for style attributes\) or a nonce\." \{file: "https:\/\/localhost:\d+\/assets\/[\w-]+\.js" line: \d+\}\]$/,
];
const scrollLockMessageWebKit =
  "Refused to apply a stylesheet because its hash, its nonce, or 'unsafe-inline' does not appear in the style-src directive of the Content Security Policy.";

/** HTTP/2 has no reason text, so the brackets are empty. WebKit on Linux writes the standard text of the status instead. */
export const unauthorized = "the server responded with a status of 401 ()";
const unauthorizedWebKitLinux = "the server responded with a status of 401 (Unauthorized)";

/** Waits until every transition is over: axe must not measure the contrast of half-transparent text. */
async function settled(page: Page): Promise<void> {
  await page.evaluate(async () => {
    const finite = document
      .getAnimations()
      .filter((animation) => animation.effect?.getComputedTiming().endTime !== Infinity);
    await Promise.allSettled(finite.map((animation) => animation.finished));
  });
}

/** 0 serious or critical axe findings on the page as it is now, and no sideways scrolling. */
export async function expectAccessible(page: Page, screen: string): Promise<void> {
  await settled(page);
  // Playwright's Firefox 159 crashes at the next action after an axe run on the sign-in page: no axe there.
  const firefox = page.context().browser()?.browserType().name() === "firefox";
  const { violations } = firefox ? { violations: [] } : await new AxeBuilder({ page }).analyze();
  const findings = violations
    .filter(({ impact }) => impact === "serious" || impact === "critical")
    .map(
      ({ id, impact, nodes }) => `${String(impact)} ${id}: ${nodes.map((n) => n.html).join("\n")}`,
    );
  expect.soft(findings, `axe on: ${screen}`).toEqual([]);
  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );
  expect.soft(overflow, `width outside the screen on: ${screen}`).toBeLessThanOrEqual(0);
}
