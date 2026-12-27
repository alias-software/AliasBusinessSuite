/** Id of the page's `<main>` (AppShell), target of the skip link. */
export const mainContentId = "alias-main";

/**
 * Moves the focus to the page's content, for when the element that has it is about to go and no closer place is
 * left. False when there is no AppShell.
 */
export function focusMainContent(): boolean {
  const main = document.getElementById(mainContentId);
  main?.focus({ preventScroll: true });
  return main !== null;
}
