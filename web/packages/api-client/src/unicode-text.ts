/**
 * Character checks of the create form, with the same results as the server (`Alias.Core.Domain.UnicodeText` and
 * .NET's `string.Trim`, D-39). The server stays the authority. The categories come from the browser's Unicode
 * version: a character assigned in a newer version than the browser knows is only refused by the server.
 */

/** .NET `char.IsWhiteSpace`. Not `\s`: JavaScript adds U+FEFF, and leaves out U+0085. */
const outerWhiteSpace =
  /^[\t-\r \u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]+|[\t-\r \u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]+$/g;

const bidiControls = /[\u200E\u200F\u061C\u202A-\u202E\u2066-\u2069]/g;

// With the `u` flag a surrogate pair is one character, so `\p{Cs}` matches unpaired surrogates only.
const controlOrSurrogate = /[\p{Cc}\p{Cs}]/u;
const formatOrLineSeparator = /[\p{Cf}\u2028\u2029]/u;
/** The same, except U+200C to U+200F and U+061C: joiners and direction marks. */
const formatExceptJoinersAndMarks = /(?![\u200C-\u200F\u061C])[\p{Cf}\u2028\u2029]/u;
/** Not a space, control, format character or combining mark, nor a Hangul filler or the blank Braille pattern. */
const visible = /[^\p{Cc}\p{Cf}\p{Z}\p{M}\u115F\u1160\u3164\uFFA0\u2800]/u;

/** `string.Trim()` of .NET. */
export function trimText(value: string): string {
  return value.replace(outerWhiteSpace, "");
}

export function removeBidiControls(value: string): string {
  return value.replace(bidiControls, "");
}

/** Length in code points, as PostgreSQL counts it: an emoji is 1. */
export function countCodePoints(value: string): number {
  return Array.from(value).length;
}

export function hasControlOrInvalidCharacter(value: string): boolean {
  return controlOrSurrogate.test(value);
}

/** Code, e-mail, phone: no invisible character at all. */
export function hasInvalidIdentifierCharacter(value: string): boolean {
  return hasControlOrInvalidCharacter(value) || formatOrLineSeparator.test(value);
}

/** Name and city: joiners and direction marks are allowed (Arabic, Persian, emoji). */
export function hasInvalidNameCharacter(value: string): boolean {
  return hasControlOrInvalidCharacter(value) || formatExceptJoinersAndMarks.test(value);
}

export function hasVisibleCharacter(value: string): boolean {
  return visible.test(value);
}
