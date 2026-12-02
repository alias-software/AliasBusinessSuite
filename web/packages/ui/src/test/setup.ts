// Test environment for the UI components (jsdom): cleanup between tests and the browser APIs that jsdom
// lacks but Radix primitives use. Visual checks (focus ring, layout, contrast in the browser) are covered by
// the Playwright screenshots of T07b; here we check structure, semantics, keyboard and translations.
import { cleanup } from "@testing-library/react";
import { afterEach } from "vitest";

afterEach(() => {
  cleanup();
  document.documentElement.removeAttribute("lang");
  document.documentElement.removeAttribute("dir");
});

class ResizeObserverStub {
  observe(): undefined {
    return undefined;
  }
  unobserve(): undefined {
    return undefined;
  }
  disconnect(): undefined {
    return undefined;
  }
}
if (!("ResizeObserver" in globalThis)) {
  // Configurable and writable so a test can replace it with a recording double (vi.stubGlobal).
  Object.defineProperty(globalThis, "ResizeObserver", {
    value: ResizeObserverStub,
    configurable: true,
    writable: true,
  });
}

const elementPrototype = Element.prototype as Partial<Element>;
elementPrototype.hasPointerCapture ??= () => false;
elementPrototype.setPointerCapture ??= () => undefined;
elementPrototype.releasePointerCapture ??= () => undefined;
elementPrototype.scrollIntoView ??= () => undefined;
