import type { CSSProperties, ReactNode } from "react";

// Standard screen-reader-only pattern: removed visually, still announced by assistive technology.
const visuallyHidden: CSSProperties = {
  position: "absolute",
  width: 1,
  height: 1,
  padding: 0,
  margin: -1,
  overflow: "hidden",
  clipPath: "inset(50%)",
  whiteSpace: "nowrap",
  border: 0,
};

export interface VisuallyHiddenProps {
  readonly children: ReactNode;
}

/** Text for assistive technology only (e.g. labels of icon-only buttons). */
export function VisuallyHidden({ children }: VisuallyHiddenProps) {
  return <span style={visuallyHidden}>{children}</span>;
}
