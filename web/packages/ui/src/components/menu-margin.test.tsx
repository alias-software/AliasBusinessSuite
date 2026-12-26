// Review CR-2: the header menus keep a margin from the screen edge. jsdom has no layout, so the test reads the
// padding that each menu gives to Radix; the margin itself was measured in the browser (T09b handover).
import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type * as DropdownMenu from "@radix-ui/react-dropdown-menu";
import type { ComponentProps, ReactElement } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderWithI18n } from "../test/render";
import { CompanySwitcher } from "./CompanySwitcher";
import { DensityProvider } from "./DensityProvider";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { UserMenu } from "./UserMenu";

const paddings = vi.hoisted(() => [] as unknown[]);

vi.mock("@radix-ui/react-dropdown-menu", async (importOriginal) => {
  const original = await importOriginal<typeof DropdownMenu>();
  return {
    ...original,
    Content: (props: ComponentProps<typeof original.Content>) => {
      paddings.push(props.collisionPadding);
      return <original.Content {...props} />;
    },
  };
});

const menus: readonly (readonly [string, ReactElement])[] = [
  [
    "company",
    <CompanySwitcher
      key="company"
      companies={[
        { id: "a", name: "Atlas Démo SARL" },
        { id: "b", name: "Oasis Démo SA" },
      ]}
      currentId="a"
      onSelect={() => undefined}
    />,
  ],
  ["language", <LanguageSwitcher key="language" />],
  ["user", <UserMenu key="user" user={{ name: "Nadia Berrada" }} />],
];

describe("header menus", () => {
  beforeEach(() => {
    paddings.length = 0;
  });

  it.each(menus)("the %s menu stays 12 px from the screen edge", async (_name, menu) => {
    const user = userEvent.setup();
    renderWithI18n(<DensityProvider>{menu}</DensityProvider>);
    screen.getByRole("button").focus();
    await user.keyboard("{Enter}");
    expect(screen.getByRole("menu")).toBeTruthy();
    expect(paddings.length).toBeGreaterThan(0);
    expect(new Set(paddings)).toEqual(new Set([12]));
  });
});
