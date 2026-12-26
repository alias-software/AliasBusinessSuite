// Direction isolation of data shown inside translated text (T09b).

/** First strong isolate, pop directional isolate. */
const firstStrongIsolate = "\u2068";
const popIsolate = "\u2069";

/** Embeddings, overrides and isolates: a value that holds one could end the isolation around it, or reorder the text. */
const embeddingsAndIsolates = /[\u202A-\u202E\u2066-\u2069]/g;
/** Holds every character that ends a paragraph for the bidirectional algorithm, and with it every open isolate. */
const controlsAndSeparators = /[\p{Cc}\u2029]+/gu;

/**
 * A user-supplied value (company, city, search term) made safe to interpolate into a translated string: its own
 * direction cannot change the order of the words, quotes or punctuation around it, and theirs cannot change its
 * order. Works for any string (toast, heading, tooltip), so the translation stays one sentence.
 *
 * For a value shown on its own, use `<bdi>` instead: the text on the page then has no extra characters, and copying
 * it gives the exact value. Do not use it in accessible names (`aria-label`, screen-reader-only text): nothing is
 * drawn there.
 */
export function isolateText(value: string): string {
  const inner = value.replace(embeddingsAndIsolates, "").replace(controlsAndSeparators, " ");
  return `${firstStrongIsolate}${inner}${popIsolate}`;
}
