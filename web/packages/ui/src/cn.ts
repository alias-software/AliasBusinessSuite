import { clsx, type ClassValue } from "clsx";
import { extendTailwindMerge } from "tailwind-merge";

// tailwind-merge must know the ALIAS theme names that are not Tailwind defaults (styles/theme.css), so
// `rounded-control` and `rounded-container` are recognised as conflicting radius utilities.
const twMerge = extendTailwindMerge({
  extend: {
    theme: {
      radius: ["control", "container", "overlay", "arch-foot"],
      shadow: ["raised", "overlay"],
    },
  },
});

/** Joins class names and resolves conflicting Tailwind utilities (the last one wins). */
export function cn(...inputs: ClassValue[]): string {
  return twMerge(clsx(inputs));
}
