import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { VisuallyHidden } from "./index";

describe("VisuallyHidden", () => {
  it("keeps its text in the markup for assistive technology while clipping it visually", () => {
    const html = renderToStaticMarkup(<VisuallyHidden>Fermer</VisuallyHidden>);

    expect(html).toContain(">Fermer</span>");
    expect(html).toContain("position:absolute");
    expect(html).toContain("clip-path:inset(50%)");
    expect(html).not.toContain("display:none");
  });
});
