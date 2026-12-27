// Review round 1 (T07a, QA findings F1–F13): focus retention, persistent live regions, focusable
// scroller, toasts, checkbox, landmarks, and the same groups in Arabic.
import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { expectNoSeriousA11yViolations } from "../test/axe";
import { renderWithI18n } from "../test/render";
import { AnnouncerProvider } from "./Announcer";
import { AppShell } from "./AppShell";
import { Button, type ButtonProps } from "./Button";
import { Checkbox } from "./Checkbox";
import { CompanySwitcher } from "./CompanySwitcher";
import { DataTable, type DataTableColumn } from "./DataTable";
import { Dialog, DialogContent, DialogTrigger } from "./Dialog";
import { Drawer, DrawerContent, DrawerTrigger } from "./Drawer";
import { EmptyState } from "./EmptyState";
import { ErrorState } from "./ErrorState";
import { Field } from "./Field";
import { Input } from "./Input";
import { LanguageSwitcher } from "./LanguageSwitcher";
import { Pagination } from "./Pagination";
import { PermissionDenied } from "./PermissionDenied";
import { Select } from "./Select";
import { LoadingState } from "./Skeleton";
import { ToastProvider } from "./Toast";
import { useToast, type ToastMessage } from "./toast-context";

interface Row {
  readonly id: string;
  readonly name: string;
}
const columns: readonly DataTableColumn<Row>[] = [
  { id: "name", header: "Nom", cell: (r) => r.name },
];
const rows: readonly Row[] = [{ id: "1", name: "Atlas" }];

describe("F1 — Button keeps focus while loading", () => {
  function Save({ onSubmit }: { readonly onSubmit: () => void }) {
    const [loading, setLoading] = useState(false);
    return (
      <form
        onSubmit={(event) => {
          event.preventDefault();
          onSubmit();
          setLoading(true);
        }}
      >
        <Button type="submit" loading={loading}>
          Enregistrer
        </Button>
      </form>
    );
  }

  it("stays the active element, ignores a second activation and announces loading", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn();
    renderWithI18n(<Save onSubmit={onSubmit} />);
    const status = screen.getByRole("status");
    expect(status.textContent).toBe("");
    await user.tab();
    const button = screen.getByRole("button", { name: "Enregistrer" });
    expect(document.activeElement).toBe(button);

    await user.keyboard("{Enter}");
    expect(onSubmit).toHaveBeenCalledOnce();
    expect(document.activeElement).toBe(button);
    expect(button.getAttribute("aria-disabled")).toBe("true");
    // Not the native `disabled`, which would drop keyboard focus (review N5).
    expect((button as HTMLButtonElement).disabled).toBe(false);
    // Same persistent region, new text.
    expect(screen.getByRole("status")).toBe(status);
    expect(status.textContent).toBe("Chargement en cours…");

    await user.keyboard("{Enter}");
    await user.click(button);
    expect(onSubmit).toHaveBeenCalledOnce();
  });
});

describe("F2 — Pagination keeps focus at the last page", () => {
  function Paged() {
    const [page, setPage] = useState(1);
    return <Pagination page={page} pageCount={3} onPageChange={setPage} />;
  }

  it("keeps focus on Next inside the navigation when the last page is reached", async () => {
    const user = userEvent.setup();
    renderWithI18n(<Paged />);
    const nav = screen.getByRole("navigation", { name: "Pagination" });
    const next = screen.getByRole("button", { name: "Page suivante" });
    next.focus();
    await user.keyboard("{Enter}{Enter}");
    expect(nav.textContent).toContain("Page 3 sur 3");
    expect(next.getAttribute("aria-disabled")).toBe("true");
    expect((next as HTMLButtonElement).disabled).toBe(false);
    expect(document.activeElement).toBe(next);
    expect(nav.contains(document.activeElement)).toBe(true);
    await user.keyboard("{Enter}");
    expect(nav.textContent).toContain("Page 3 sur 3");
  });
});

describe("Pagination announcement (T09d F-1)", () => {
  const paged = (page: number, announce: boolean) => (
    <AnnouncerProvider>
      <Pagination page={page} pageCount={3} onPageChange={vi.fn()} announce={announce} />
    </AnnouncerProvider>
  );
  const spoken = () => document.querySelector("[data-alias-announcer]")?.textContent;

  it("speaks through the app's announcer only: on a page change, and on appearing when asked", async () => {
    const { rerender, unmount } = renderWithI18n(paged(1, false));
    expect(
      screen.getByRole("navigation", { name: "Pagination" }).querySelector("[aria-live]"),
    ).toBeNull();
    await new Promise((resolve) => setTimeout(resolve, 100));
    expect(spoken()).toBe("");
    rerender(paged(2, false));
    await waitFor(() => {
      expect(spoken()).toBe("Page 2 sur 3");
    });
    unmount();
    renderWithI18n(paged(3, true));
    await waitFor(() => {
      expect(spoken()).toBe("Page 3 sur 3");
    });
  });
});

describe("F3 — persistent live regions", () => {
  function Loader() {
    const [loading, setLoading] = useState(true);
    return (
      <>
        <button
          type="button"
          onClick={() => {
            setLoading(false);
          }}
        >
          done
        </button>
        {loading ? <LoadingState /> : <p>Contenu</p>}
      </>
    );
  }

  it("LoadingState announces through the provider's region, which outlives it", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <AnnouncerProvider>
        <Loader />
      </AnnouncerProvider>,
    );
    const region = document.querySelector("[data-alias-announcer]");
    expect(region?.getAttribute("role")).toBe("status");
    expect(region?.getAttribute("aria-live")).toBe("polite");
    await waitFor(() => {
      expect(region?.textContent).toBe("Chargement en cours…");
    });
    await user.click(screen.getByRole("button", { name: "done" }));
    expect(document.querySelector("[data-alias-announcer]")).toBe(region);
    expect(region?.textContent).toBe("");
  });

  it("EmptyState is not a live region; with `announce` it uses the provider", async () => {
    const { rerender } = renderWithI18n(
      <AnnouncerProvider>
        <EmptyState title="Aucun résultat" />
      </AnnouncerProvider>,
    );
    const region = document.querySelector("[data-alias-announcer]");
    expect(screen.getAllByRole("status")).toEqual([region]);
    rerender(
      <AnnouncerProvider>
        <EmptyState title="Aucun résultat" announce />
      </AnnouncerProvider>,
    );
    await waitFor(() => {
      expect(region?.textContent).toBe("Aucun résultat");
    });
  });

  it("DataTable keeps one status region while loading toggles", async () => {
    const { rerender } = renderWithI18n(
      <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="Comptes" />,
    );
    const status = screen.getByRole("status");
    expect(status.textContent).toBe("");
    rerender(
      <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="Comptes" loading />,
    );
    expect(screen.getByRole("status")).toBe(status);
    await waitFor(() => {
      expect(status.textContent).toBe("Chargement des données…");
    });
    rerender(<DataTable columns={columns} data={[]} getRowId={(r) => r.id} caption="Comptes" />);
    expect(screen.getByRole("status")).toBe(status);
    expect(status.textContent).toBe("");
  });
});

describe("F4 — DataTable scroller is keyboard reachable", () => {
  // Since review N6/R2-4 it is a named, focusable region only when it overflows: the keyboard and naming
  // checks with a measured overflow are in review2.test.tsx ("N6/R2-4").
  it("wraps the table and keeps the global focus ring", () => {
    const { container } = renderWithI18n(
      <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="Comptes" />,
    );
    const scroller = container.querySelector("table")?.parentElement;
    expect(scroller?.className).toMatch(/overflow-x-auto/);
    expect(scroller?.className).not.toMatch(/outline-none/);
  });
});

describe("F5/F7/F8 — toasts", () => {
  function Trigger({ message }: { readonly message: ToastMessage }) {
    const toast = useToast();
    return (
      <Button
        onClick={() => {
          toast.show(message);
        }}
      >
        Afficher
      </Button>
    );
  }

  it("announces the title politely, and assertively for errors (Radix live region)", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <ToastProvider>
        <Trigger message={{ title: "Compte enregistré", tone: "success" }} />
      </ToastProvider>,
    );
    await user.click(screen.getByRole("button", { name: "Afficher" }));
    await waitFor(() => {
      const polite = [...document.querySelectorAll("[aria-live='polite']")].find((node) =>
        node.textContent.includes("Compte enregistré"),
      );
      expect(polite?.getAttribute("role")).toBe("status");
    });
  });

  it("uses an assertive region for danger", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <ToastProvider>
        <Trigger message={{ title: "Échec de l'enregistrement", tone: "danger" }} />
      </ToastProvider>,
    );
    await user.click(screen.getByRole("button", { name: "Afficher" }));
    await waitFor(() => {
      const assertive = [...document.querySelectorAll("[aria-live='assertive']")].find((node) =>
        node.textContent.includes("Échec de l'enregistrement"),
      );
      expect(assertive).toBeDefined();
    });
  });

  it("closes info toasts after their duration but keeps danger toasts until dismissed", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      renderWithI18n(
        <ToastProvider>
          <Trigger message={{ title: "Info courte", tone: "info", duration: 1000 }} />
          <Trigger message={{ title: "Erreur durable", tone: "danger", duration: 1000 }} />
        </ToastProvider>,
      );
      const [info, danger] = screen.getAllByRole("button", { name: "Afficher" });
      act(() => {
        if (info) fireEvent.click(info);
        if (danger) fireEvent.click(danger);
      });
      expect(screen.getByText("Info courte")).toBeTruthy();
      act(() => {
        vi.advanceTimersByTime(10_000);
      });
      await waitFor(() => {
        expect(screen.queryByText("Info courte")).toBeNull();
      });
      expect(screen.getByText("Erreur durable")).toBeTruthy();
    } finally {
      vi.useRealTimers();
    }
  });

  it("lets clicks through the empty viewport and swipes towards the end edge (RTL aware)", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <ToastProvider>
        <Trigger message={{ title: "مرحبا", tone: "info" }} />
      </ToastProvider>,
      { locale: "ar" },
    );
    const viewport = screen.getByRole("region", { name: /الإشعارات/ }).querySelector("ol");
    expect(viewport?.className).toMatch(/\bpointer-events-none\b/);
    await user.click(screen.getByRole("button", { name: "Afficher" }));
    const toast = screen.getByText("مرحبا").closest("li");
    expect(toast?.className).toMatch(/\bpointer-events-auto\b/);
    expect(toast?.getAttribute("data-swipe-direction")).toBe("left");
  });
});

describe("F6 — Drawer keyboard flow", () => {
  it("opens from the keyboard, cycles focus inside and returns focus to the trigger", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <Drawer>
        <DrawerTrigger asChild>
          <Button>Nouveau client</Button>
        </DrawerTrigger>
        <DrawerContent title="Nouveau client" footer={<Button>Créer</Button>}>
          <input aria-label="Nom" />
        </DrawerContent>
      </Drawer>,
    );
    await user.tab();
    const trigger = screen.getByRole("button", { name: "Nouveau client" });
    expect(document.activeElement).toBe(trigger);
    await user.keyboard("{Enter}");
    const drawer = screen.getByRole("dialog", { name: "Nouveau client" });
    const visited = new Set<Element | null>();
    for (let i = 0; i < 6; i += 1) {
      await user.tab();
      visited.add(document.activeElement);
      expect(drawer.contains(document.activeElement)).toBe(true);
    }
    // Close button, field and footer action are all reached (the cycle wraps).
    expect(visited.size).toBe(3);
    await user.keyboard("{Escape}");
    expect(document.activeElement).toBe(trigger);
  });
});

describe("F9 — Checkbox", () => {
  it("has a 24px target, merged descriptions and an inline error", async () => {
    renderWithI18n(
      <>
        <p id="external">Lien externe</p>
        <Checkbox
          label="J'accepte les conditions"
          description="Obligatoire pour continuer"
          aria-describedby="external"
          error={{ key: "validation.required" }}
        />
      </>,
    );
    const checkbox = screen.getByRole("checkbox", { name: "J'accepte les conditions" });
    expect(checkbox.className).toMatch(/\bsize-6\b/);
    expect(checkbox.getAttribute("aria-invalid")).toBe("true");
    const texts = (checkbox.getAttribute("aria-describedby") ?? "")
      .split(" ")
      .map((id) => document.getElementById(id)?.textContent);
    expect(texts).toEqual([
      "Lien externe",
      "Obligatoire pour continuer",
      "Ce champ est obligatoire.",
    ]);
    await expectNoSeriousA11yViolations();
  });
});

describe("F11/F12/F13 — shell details", () => {
  it("puts the offline banner in the banner landmark and suppresses the main focus ring", () => {
    Object.defineProperty(window.navigator, "onLine", { configurable: true, get: () => false });
    try {
      renderWithI18n(
        <AppShell navigation={[{ id: "a", label: "Comptes clients", href: "/a" }]}>
          <h1>Comptes</h1>
        </AppShell>,
      );
      const banner = screen.getByRole("banner");
      expect(within(banner).getByText("Vous êtes hors ligne.")).toBeTruthy();
      expect(screen.getByRole("main").className).toMatch(/\boutline-none\b/);
      expect(screen.getByText("Comptes clients").getAttribute("title")).toBe("Comptes clients");
    } finally {
      Object.defineProperty(window.navigator, "onLine", { configurable: true, get: () => true });
    }
  });

  it("CompanySwitcher exposes the full company name on truncated text", () => {
    renderWithI18n(
      <CompanySwitcher
        companies={[
          { id: "1", name: "Société de distribution du Nord" },
          { id: "2", name: "Rif" },
        ]}
        currentId="1"
        onSelect={vi.fn()}
      />,
    );
    expect(screen.getByText("Société de distribution du Nord").getAttribute("title")).toBe(
      "Société de distribution du Nord",
    );
  });
});

describe("F6 — axe in Arabic (RTL) per component group", () => {
  it("controls", async () => {
    renderWithI18n(
      <>
        <Field label="الاسم" hint="مساعدة" error={{ key: "validation.required" }}>
          {(control) => <Input {...control} />}
        </Field>
        <Field label="البلد">
          {(control) => <Select {...control} options={[{ value: "ma", label: "المغرب" }]} />}
        </Field>
        <Checkbox label="نشط" />
        <Button loading={false}>حفظ</Button>
      </>,
      { locale: "ar" },
    );
    await expectNoSeriousA11yViolations();
  });

  it("states and data", async () => {
    renderWithI18n(
      <AnnouncerProvider>
        <LoadingState />
        <EmptyState />
        <ErrorState onRetry={vi.fn()} />
        <PermissionDenied />
        <DataTable columns={columns} data={rows} getRowId={(r) => r.id} caption="الحسابات" />
        <Pagination page={1} pageCount={2} onPageChange={vi.fn()} />
      </AnnouncerProvider>,
      { locale: "ar" },
    );
    await expectNoSeriousA11yViolations();
  });

  it("overlays and shell", async () => {
    const user = userEvent.setup();
    renderWithI18n(
      <AppShell
        navigation={[{ id: "a", label: "الحسابات", href: "/a", current: true }]}
        headerEnd={
          <>
            <CompanySwitcher
              companies={[
                { id: "1", name: "أطلس" },
                { id: "2", name: "الريف" },
              ]}
              currentId="1"
              onSelect={vi.fn()}
            />
            <LanguageSwitcher />
          </>
        }
      >
        <Dialog>
          <DialogTrigger asChild>
            <Button>فتح</Button>
          </DialogTrigger>
          <DialogContent title="تأكيد" description="هل أنت متأكد؟" />
        </Dialog>
      </AppShell>,
      { locale: "ar" },
    );
    await expectNoSeriousA11yViolations();
    await user.click(screen.getByRole("button", { name: "فتح" }));
    await expectNoSeriousA11yViolations(screen.getByRole("dialog"));
  });
});

describe("N-5 — Button asChild", () => {
  it("renders only the child (no icon or loading status); those props are a type error", () => {
    const { container } = renderWithI18n(
      <Button asChild variant="secondary">
        <a href="/accounts">Comptes</a>
      </Button>,
    );
    const link = screen.getByRole("link", { name: "Comptes" });
    expect(container.firstElementChild).toBe(link);
    expect(link.querySelector("svg")).toBeNull();
    expect(screen.queryByRole("status")).toBeNull();
    // Compile-time guard (checked by `pnpm typecheck`).
    // @ts-expect-error -- icon is not available with asChild
    const withIcon: ButtonProps = { asChild: true, icon: "x" };
    // @ts-expect-error -- loading is not available with asChild
    const withLoading: ButtonProps = { asChild: true, loading: true };
    expect([withIcon.asChild, withLoading.asChild]).toEqual([true, true]);
  });
});

describe("N-6 — Checkbox indeterminate", () => {
  it("shows the dash for an uncontrolled defaultChecked='indeterminate' (driven by Radix data-state)", async () => {
    const user = userEvent.setup();
    renderWithI18n(<Checkbox label="Tout sélectionner" defaultChecked="indeterminate" />);
    const checkbox = screen.getByRole("checkbox", { name: "Tout sélectionner" });
    expect(checkbox.getAttribute("aria-checked")).toBe("mixed");
    expect(checkbox.getAttribute("data-state")).toBe("indeterminate");
    const [check, dash] = [...checkbox.querySelectorAll("svg")];
    // The visible icon follows the root's data-state, not the `checked` prop.
    expect(check?.getAttribute("class")).toMatch(/group-data-\[state=indeterminate\]:hidden/);
    expect(dash?.getAttribute("class")).toMatch(
      /\bhidden\b.*group-data-\[state=indeterminate\]:block/,
    );
    await user.click(checkbox);
    expect(checkbox.getAttribute("data-state")).toBe("checked");
  });
});
