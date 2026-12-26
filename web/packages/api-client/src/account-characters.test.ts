/// <reference types="vite/client" />
/**
 * D-39 character rules: the form gives the same result as the server for the server's own test cases.
 *
 * The characters are read from the server's test file `AccountFormatCharacterTests.cs`, not copied, so a case added
 * or moved there runs here too. The rules of that file about which list applies to which field are repeated below.
 * The cases of `AccountRulesTests.cs` about characters and code points are listed by hand (its data is C# code).
 */
import { describe, expect, it } from "vitest";
import {
  accountRules,
  emptyAccountDraft,
  isValidEmail,
  normalizeAccountDraft,
  toCreateAccountRequest,
  validateAccountDraft,
  type AccountDraft,
  type AccountField,
} from "./account-rules";

const sources = import.meta.glob<string>(
  "../../../../tests/Alias.Crm.Tests/Accounts/AccountFormatCharacterTests.cs",
  { eager: true, query: "?raw", import: "default" },
);

function serverTests(): string {
  const source = Object.values(sources)[0];
  if (source === undefined) throw new Error("AccountFormatCharacterTests.cs was not found");
  return source;
}

/** The C# string literals in a piece of source, decoded. */
function literals(source: string): string[] {
  return [...source.matchAll(/"((?:[^"\\]|\\.)*)"/g)].map(([, text = ""]) => {
    const decoded = text.replace(/\\U([0-9A-F]{8})|\\u([0-9A-F]{4})/g, (_match, long, short) =>
      String.fromCodePoint(Number.parseInt(String(long ?? short), 16)),
    );
    if (decoded.includes("\\")) throw new Error(`Unknown C# escape in "${text}"`);
    return decoded;
  });
}

/** The initial values of a `string[]` field. */
function characterList(name: string): string[] {
  const match = new RegExp(`string\\[\\] ${name} =\\s*\\{([^}]*)\\}`).exec(serverTests());
  const values = literals(match?.[1] ?? "");
  if (values.length === 0) throw new Error(`No characters found in ${name}`);
  return values;
}

/** The `[InlineData("…")]` values of a test method. */
function inlineData(method: string): string[] {
  const match = new RegExp(`((?:\\[InlineData\\([^\\n]*\\)\\]\\s*)+)public void ${method}\\(`).exec(
    serverTests(),
  );
  const values = literals(match?.[1] ?? "");
  if (values.length === 0) throw new Error(`No InlineData found for ${method}`);
  return values;
}

const allowedInNames = characterList("AllowedInNames");
const bidiControls = characterList("BidiControls");
const alwaysRefused = characterList("AlwaysRefused");
const all = [...new Set([...alwaysRefused, ...bidiControls, ...allowedInNames])];
const refusedInNames = all.filter((character) => !allowedInNames.includes(character));

const label = (text: string) =>
  Array.from(text, (character) => {
    const hex = (character.codePointAt(0) ?? 0).toString(16).toUpperCase();
    return `U+${hex.padStart(4, "0")}`;
  }).join(" ");

const draftOf = (values: Partial<AccountDraft>): AccountDraft => ({
  ...emptyAccountDraft,
  name: "Atlas",
  ...values,
});
const errorsOf = (values: Partial<AccountDraft>) => validateAccountDraft(draftOf(values));
const invalidCharacters = (field: AccountField) => [
  { field, messageKey: "validation.invalid_characters" },
];

/** A valid value of the field that holds the character between two ordinary ones. */
const around: Partial<Record<AccountField, (character: string) => string>> = {
  name: (character) => `Atl${character}as`,
  code: (character) => `CLI${character}01`,
  email: (character) => `ach${character}ats@atlas.example`,
  phone: (character) => `0522${character}00`,
  city: (character) => `Ra${character}bat`,
};
const holding = (field: AccountField, character: string) => ({
  [field]: around[field]?.(character) ?? character,
});
const cases = (fields: readonly AccountField[], characters: readonly string[]) =>
  fields.flatMap((field) =>
    characters.map((character) => [field, label(character), character] as const),
  );

describe("characters of the server's AccountFormatCharacterTests.cs", () => {
  it("reads every list of the server's file", () => {
    // Lower bounds: the lists may grow. Each holds a known member, so a parsing mistake shows up.
    expect(allowedInNames.length).toBeGreaterThanOrEqual(5);
    expect(bidiControls.length).toBeGreaterThanOrEqual(12);
    expect(alwaysRefused.length).toBeGreaterThanOrEqual(16);
    expect(allowedInNames).toContain("\u061C");
    expect(bidiControls).toContain("\u2069");
    expect(alwaysRefused).toContain("\u{E0067}");
    expect(inlineData("InvisibleNameIsRequired").length).toBeGreaterThanOrEqual(9);
    expect(inlineData("VisibleNameIsAccepted").length).toBeGreaterThanOrEqual(7);
    expect(all.every((character) => Array.from(character).length === 1)).toBe(true);
  });

  it.each([
    ...cases(["code", "email"], all),
    ...cases(["name", "city"], refusedInNames),
    ...cases(
      ["phone"],
      all.filter((character) => !bidiControls.includes(character)),
    ),
  ])("%s refuses %s", (field, _label, character) => {
    expect(errorsOf(holding(field, character))).toEqual(invalidCharacters(field));
  });

  it.each(cases(["name", "city"], allowedInNames))(
    "%s accepts and keeps %s",
    (field, _label, character) => {
      const draft = draftOf(holding(field, character));
      expect(validateAccountDraft(draft)).toEqual([]);
      expect(normalizeAccountDraft(draft)[field]).toBe(draft[field]);
    },
  );

  it.each(bidiControls.map((control) => [label(control), control] as const))(
    "a phone loses %s, then the spaces around it",
    (_label, control) => {
      const draft = draftOf({ phone: `${control} +212 ${control}522 00 00 00 ${control}` });
      expect(validateAccountDraft(draft)).toEqual([]);
      expect(toCreateAccountRequest(draft).phone).toBe("+212 522 00 00 00");
    },
  );

  it("sends no phone when it holds only bidirectional controls and spaces", () => {
    expect(toCreateAccountRequest(draftOf({ phone: "\u202A \u202C" }))).not.toHaveProperty("phone");
  });

  it.each(inlineData("InvisibleNameIsRequired").map((name) => [label(name), name] as const))(
    "the invisible name %s counts as missing",
    (_label, name) => {
      expect(errorsOf({ name })).toEqual([{ field: "name", messageKey: "validation.required" }]);
    },
  );

  it.each(inlineData("VisibleNameIsAccepted").map((name) => [label(name), name] as const))(
    "the name %s is accepted",
    (_label, name) => {
      expect(errorsOf({ name })).toEqual([]);
    },
  );
});

describe("characters and code points of the server's AccountRulesTests.cs", () => {
  const astral = "\u{20000}";
  const emoji = "\u{1F600}";

  it.each([
    ["name", "Atlas\u0000N"],
    ["name", "Atlas\u0007N"],
    ["name", "Atlas\tN"],
    ["name", "Atlas\nN"],
    ["name", "Atlas\u007FN"],
    ["name", "Atlas\u0085N"],
    ["name", "Atlas\u009FN"],
    ["code", "C\u00001"],
    ["ice", "00123456700008\u0000"],
    ["email", "a\u0000b@atlas.example"],
    ["phone", "0522\u0000"],
    ["city", "Ra\u001Fbat"],
    // Unpaired surrogates (UnicodeText.HasControlOrInvalidCharacter), alone in the name too.
    ["name", "Atlas\uD800"],
    ["name", "\uDC00"],
    ["code", "\uDC00\uD800"],
    ["countryCode", "M\u0000A"],
  ] as const)("%s refuses the control character or surrogate in %j", (field, value) => {
    expect(errorsOf({ [field]: value })).toEqual(invalidCharacters(field));
  });

  it("counts lengths in code points", () => {
    const { name, code, phone, city } = accountRules;
    expect(errorsOf({ name: emoji })).toEqual([
      { field: "name", messageKey: "validation.min_length", params: { min: name.min } },
    ]);
    const atLimit = {
      name: astral.repeat(name.max),
      code: astral.repeat(code.max),
      phone: astral.repeat(phone.max),
      city: astral.repeat(city.max),
    };
    expect(errorsOf(atLimit)).toEqual([]);
    expect(
      errorsOf({
        name: atLimit.name + astral,
        code: atLimit.code + astral,
        phone: atLimit.phone + astral,
        city: atLimit.city + astral,
      }),
    ).toEqual(
      ([name, code, phone, city] as const).map(({ max }, index) => ({
        field: (["name", "code", "phone", "city"] as const)[index],
        messageKey: "validation.max_length",
        params: { max },
      })),
    );
  });

  it.each(["\u0660", "\u06F0", "\uFF10", "\u0966"])("the ICE refuses the digit %s", (zero) => {
    expect(errorsOf({ ice: zero.repeat(15) })).toEqual([
      { field: "ice", messageKey: "validation.ice" },
    ]);
  });
});

describe("order of the checks", () => {
  it("reports one error per field: characters before length, visible before characters", () => {
    expect(errorsOf({ name: `\u200B${"x".repeat(300)}` })).toEqual(invalidCharacters("name"));
    expect(errorsOf({ code: `\u200B${"x".repeat(300)}` })).toEqual(invalidCharacters("code"));
    expect(errorsOf({ email: "\u200Bnot an address" })).toEqual(invalidCharacters("email"));
  });

  it("trims as .NET does: U+0085 is white space, U+FEFF is not", () => {
    expect(toCreateAccountRequest(draftOf({ name: "\u0085\u2028 Atlas\u00A0\u3000" })).name).toBe(
      "Atlas",
    );
    // JavaScript's trim() would remove it and hide the server's refusal.
    expect(errorsOf({ name: "\uFEFFAtlas" })).toEqual(invalidCharacters("name"));
  });

  it("strips the phone before checking its length", () => {
    expect(errorsOf({ phone: `\u202A${"1".repeat(accountRules.phone.max)}\u202C` })).toEqual([]);
  });

  it("makes no mailto link of an address with an invisible character", () => {
    expect(isValidEmail("achats@atlas.example")).toBe(true);
    expect(isValidEmail("ach\u200Bats@atlas.example")).toBe(false);
  });
});
