import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Plus } from "lucide-react";
import { describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { Button } from "./Button";
import { Checkbox } from "./Checkbox";
import { Field } from "./Field";
import { IconButton } from "./IconButton";
import { Input } from "./Input";
import { Select } from "./Select";

describe("Button", () => {
  it("is a native button (type=button), keyboard operable and focusable", async () => {
    const user = userEvent.setup();
    const onClick = vi.fn();
    renderWithI18n(<Button onClick={onClick}>Enregistrer</Button>);
    const button = screen.getByRole("button", { name: "Enregistrer" });
    expect(button.getAttribute("type")).toBe("button");

    await user.tab();
    expect(document.activeElement).toBe(button);
    await user.keyboard("{Enter}");
    await user.keyboard(" ");
    expect(onClick).toHaveBeenCalledTimes(2);
    // The global :focus-visible ring is not suppressed.
    expect(button.className).not.toMatch(/outline-none/);
    await expectNoSeriousA11yViolations();
  });

  it("is busy, aria-disabled and inert to activation while loading, but stays focusable", async () => {
    const user = userEvent.setup();
    const onClick = vi.fn();
    renderWithI18n(
      <Button loading onClick={onClick}>
        Enregistrer
      </Button>,
    );
    const button = screen.getByRole<HTMLButtonElement>("button", { name: "Enregistrer" });
    expect(button.getAttribute("aria-busy")).toBe("true");
    expect(button.getAttribute("aria-disabled")).toBe("true");
    expect(button.disabled).toBe(false);
    await user.click(button);
    expect(onClick).not.toHaveBeenCalled();
    expect(screen.getByRole("status").textContent).toBe("Chargement en cours…");
  });

  it("renders a link with button styles (asChild)", () => {
    renderWithI18n(
      <Button asChild variant="secondary">
        <a href="/accounts">Comptes</a>
      </Button>,
    );
    const link = screen.getByRole("link", { name: "Comptes" });
    expect(link.className).toMatch(/border-border-input/);
  });

  it("uses only logical-direction utilities", () => {
    renderWithI18n(<Button icon={<Plus aria-hidden="true" />}>Créer</Button>);
    expect(screen.getByRole("button").className).not.toMatch(/\b(ml|mr|pl|pr)-/);
  });
});

describe("IconButton", () => {
  it("has the label as accessible name and tooltip", async () => {
    renderWithI18n(<IconButton label="Ajouter" icon={<Plus />} />);
    const button = screen.getByRole("button", { name: "Ajouter" });
    expect(button.getAttribute("title")).toBe("Ajouter");
    await expectNoSeriousA11yViolations();
  });
});

describe("Field + Input", () => {
  it("links the label, hint and translated error to the control", async () => {
    renderWithI18n(
      <Field
        label="Adresse e-mail"
        hint="Adresse professionnelle"
        error={{ key: "validation.email" }}
        required
      >
        {(control) => <Input type="email" {...control} />}
      </Field>,
    );
    const input = screen.getByLabelText(/Adresse e-mail/);
    expect(input.getAttribute("aria-invalid")).toBe("true");
    expect(input.hasAttribute("required")).toBe(true);
    const describedBy = (input.getAttribute("aria-describedby") ?? "").split(" ");
    const texts = describedBy.map((id) => document.getElementById(id)?.textContent);
    expect(texts).toEqual(["Adresse professionnelle", "Saisissez une adresse e-mail valide."]);
    await expectNoSeriousA11yViolations();
  });

  it("translates the error in Arabic, with plural interpolation (3: few)", () => {
    renderWithI18n(
      <Field label="الاسم" error={{ key: "validation.minLength", values: { min: 3, count: 3 } }}>
        {(control) => <Input {...control} />}
      </Field>,
      { locale: "ar" },
    );
    expect(screen.getByText("أدخل 3 أحرف على الأقل.")).toBeTruthy();
  });

  it("accepts typing from the keyboard", async () => {
    const user = userEvent.setup();
    renderWithI18n(<Field label="Nom">{(control) => <Input {...control} />}</Field>);
    await user.tab();
    await user.keyboard("ALIAS");
    expect(screen.getByLabelText<HTMLInputElement>("Nom").value).toBe("ALIAS");
  });
});

describe("Select", () => {
  const options = [
    { value: "ma", label: "Maroc" },
    { value: "fr", label: "France" },
  ];

  it("is a labelled native select with a translated empty option", async () => {
    const user = userEvent.setup();
    const onChange = vi.fn();
    renderWithI18n(
      <Field label="Pays">
        {(control) => <Select {...control} options={options} onChange={onChange} />}
      </Field>,
    );
    const select = screen.getByLabelText("Pays");
    expect(screen.getByRole("option", { name: "Sélectionner…" })).toBeTruthy();
    await user.selectOptions(select, "fr");
    expect((select as HTMLSelectElement).value).toBe("fr");
    expect(onChange).toHaveBeenCalled();
    await expectNoSeriousA11yViolations();
  });

  it("places the chevron on the end side (mirrors in RTL)", () => {
    const { container } = renderWithI18n(<Select aria-label="Pays" options={options} />, {
      locale: "ar",
    });
    expect(screen.getByRole("option", { name: "اختر…" })).toBeTruthy();
    expect(container.querySelector("svg")?.getAttribute("class")).toMatch(/\bend-3\b/);
    expect(screen.getByRole("combobox").className).toMatch(/\bpe-9\b/);
  });
});

describe("Checkbox", () => {
  it("toggles with the keyboard and its label", async () => {
    const user = userEvent.setup();
    const onCheckedChange = vi.fn();
    renderWithI18n(
      <Checkbox
        label="Client actif"
        description="Visible dans les listes"
        onCheckedChange={onCheckedChange}
      />,
    );
    const checkbox = screen.getByRole("checkbox", { name: "Client actif" });
    expect(checkbox.getAttribute("aria-checked")).toBe("false");
    await user.tab();
    expect(document.activeElement).toBe(checkbox);
    await user.keyboard(" ");
    expect(checkbox.getAttribute("aria-checked")).toBe("true");
    await user.click(screen.getByText("Client actif"));
    expect(checkbox.getAttribute("aria-checked")).toBe("false");
    expect(onCheckedChange).toHaveBeenCalledTimes(2);
    expect(checkbox.getAttribute("aria-describedby")).toBeTruthy();
    await expectNoSeriousA11yViolations();
  });
});
