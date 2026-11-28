// Semgrep rule-test fixture for .semgrep/alias.yml (outside the pnpm workspace; never built).
import React from "react";

export function Unsafe({ html }: { html: string }) {
  // ruleid: alias-react-dangerously-set-inner-html
  return <div dangerouslySetInnerHTML={{ __html: html }} />;
}

export function UnsafeWithChildren({ html }: { html: string }) {
  // ruleid: alias-react-dangerously-set-inner-html
  return <section dangerouslySetInnerHTML={{ __html: html }}></section>;
}

export function UnsafeCreateElement(html: string) {
  // ruleid: alias-react-dangerously-set-inner-html
  return React.createElement("div", { dangerouslySetInnerHTML: { __html: html } });
}

export function Safe({ text }: { text: string }) {
  // ok: alias-react-dangerously-set-inner-html
  return <div>{text}</div>;
}
