// Médina arch shape (monograms, state icons, brand mark): a semicircular top and small feet. The element sets
// its width in the per-element custom property `--alias-arch-w`; the height is 1.15 x the width and the top
// radius is half the width (a `rounded-t-full` would also flatten the feet: CSS scales all radii together).
// The shape is symmetric, so it needs no mirroring in right-to-left layouts.
export const archShapeClassName =
  "w-(--alias-arch-w) h-[calc(var(--alias-arch-w)*1.15)] rounded-t-[calc(var(--alias-arch-w)/2)] rounded-b-arch-foot";
