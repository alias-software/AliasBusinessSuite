import type { FullConfig, Reporter, TestCase, TestResult } from "@playwright/test/reporter";

/** Prints how many tests each project ran (skipped ones do not count). run.mjs reads the line: a full run must have run all. */
export default class ProjectCount implements Reporter {
  readonly #counts = new Map<string, number>();

  onBegin(config: FullConfig) {
    for (const { name } of config.projects) this.#counts.set(name, 0);
  }

  onTestEnd(test: TestCase, result: TestResult) {
    const name = test.parent.project()?.name ?? "";
    if (result.status !== "skipped") this.#counts.set(name, (this.#counts.get(name) ?? 0) + 1);
  }

  onEnd() {
    console.log(
      `Tests per project: ${[...this.#counts].map(([name, count]) => `${name}=${String(count)}`).join(" ")}`,
    );
  }

  printsToStdio() {
    return false;
  }
}
