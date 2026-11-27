import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

export default defineConfig({
  plugins: [react()],
  build: {
    outDir: "dist",
    // Maps are generated for internal debugging only: no sourceMappingURL in the bundles (never served).
    sourcemap: "hidden",
  },
  server: {
    host: "localhost",
    strictPort: true,
  },
});
