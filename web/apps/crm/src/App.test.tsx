import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { App } from "./App";

describe("App", () => {
  it("renders the root in French, left-to-right, by default", () => {
    const html = renderToStaticMarkup(<App />);

    expect(html).toContain('lang="fr"');
    expect(html).toContain('dir="ltr"');
    expect(html).toContain("<h1>ALIAS CRM</h1>");
  });
});
