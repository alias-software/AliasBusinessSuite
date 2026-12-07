import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
    // Whole-app tests (sign-in, list, drawers) render the full tree on every keystroke.
    testTimeout: 20000,
  },
});
