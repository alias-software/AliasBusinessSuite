// A word starts with a letter or a digit; combining marks (\p{M}) belong to it, so a decomposed (NFD) name
// such as "Socie\u0301te\u0301" is still one word (review round 5 L-3).
const wordPattern = /[\p{L}\p{N}][\p{L}\p{M}\p{N}'’.-]*/gu;
// First letter of a word with its combining marks (a mark that NFC cannot compose stays on its letter).
const initialPattern = /^[\p{L}\p{N}]\p{M}*/u;

/**
 * Up to two initials: the first letter of the first two words ("Sahara Emballages SA" → "SE"), or the first
 * letter of a single word. NFC-normalised, upper-cased without locale rules, so the result is the same in
 * every UI locale. Empty when the name has no letter or digit (the monogram then shows an icon).
 */
export function initialsOf(name: string): string {
  const words = name.normalize("NFC").match(wordPattern) ?? [];
  return words
    .slice(0, 2)
    .map((word) => initialPattern.exec(word)?.[0] ?? "")
    .join("")
    .toUpperCase();
}
