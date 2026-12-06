const wordPattern = /[\p{L}\p{N}][\p{L}\p{N}'’.-]*/gu;

/**
 * Up to two initials: the first letter of the first two words ("Sahara Emballages SA" → "SE"), or the first
 * letter of a single word. Upper-cased without locale rules, so the result is the same in every UI locale.
 */
export function initialsOf(name: string): string {
  const words = name.match(wordPattern) ?? [];
  return words
    .slice(0, 2)
    .map((word) => Array.from(word)[0] ?? "")
    .join("")
    .toUpperCase();
}
