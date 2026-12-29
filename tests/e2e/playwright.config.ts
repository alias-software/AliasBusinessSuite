import { defineConfig, devices } from "@playwright/test";

// Set by run.mjs. Never point these tests at another server: they create accounts and lock a user out.
const baseURL = process.env["ALIAS_E2E_URL"];
if (!baseURL) throw new Error("Start the end-to-end tests with `pnpm e2e` (tests/e2e/run.mjs).");
const ci = Boolean(process.env["CI"]);
const screens = Boolean(process.env["ALIAS_E2E_SCREENS"]);

const desktop = { viewport: { width: 1440, height: 900 } };
const suites = {
  dependencies: ["sessions"],
  testIgnore: ["**/*.setup.ts", "**/screens.spec.ts"],
};

export default defineConfig({
  testDir: "./specs",
  outputDir: "./test-results/failures",
  fullyParallel: true,
  forbidOnly: true,
  // A test that needs a second try is broken: it fails.
  retries: 0,
  workers: ci ? 2 : 4,
  timeout: 60_000,
  // In CI a hanging run ends before the job does, so that the stack is removed and the results are searched for secrets.
  globalTimeout: ci ? 15 * 60_000 : 0,
  expect: { timeout: 10_000 },
  // No HTML report: it stores the arguments of each step, the password included.
  reporter: [["list"], ["./support/project-count.ts"]],
  use: {
    baseURL,
    // The host's certificate is generated for each run and known to nobody.
    ignoreHTTPSErrors: true,
    // Not French: the app opens in French whatever the browser's language.
    locale: "en-US",
    timezoneId: "Africa/Casablanca",
    screenshot: "only-on-failure",
    // Recorded by the "watch" fixture (support/test.ts), after the sign-in.
    trace: "off",
  },
  projects: [
    { name: "sessions", testMatch: "**/*.setup.ts" },
    ...(screens
      ? [
          {
            name: "screens",
            dependencies: ["sessions"],
            testMatch: "**/screens.spec.ts",
            use: {
              ...devices["Desktop Chrome"],
              ...desktop,
              // With scrollbars, like a real desktop browser: the page keeps their space free (T09b).
              launchOptions: { ignoreDefaultArgs: ["--hide-scrollbars"] },
            },
          },
        ]
      : [
          { name: "chromium", ...suites, use: { ...devices["Desktop Chrome"], ...desktop } },
          {
            name: "firefox",
            ...suites,
            grep: /main path, fr, 1440 px/,
            use: { ...devices["Desktop Firefox"], ...desktop },
          },
          {
            name: "webkit",
            ...suites,
            grep: /main path, ar, 390 px/,
            use: { ...devices["Desktop Safari"], ...desktop },
          },
        ]),
  ],
});
