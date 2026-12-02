// Review round 2 (T07a): announcer ownership (R2-1) and placement outside aria-hidden subtrees (N1),
// DataTable first-load announcement (N2), measured sticky-header offset (N3), inactive hover styles (N7),
// the asChild aria-disabled guard (R2-2) and the overflow-only table scroller (N6/R2-4).
import { act, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { renderWithI18n } from "../test/render";
import { AnnouncerProvider } from "./Announcer";
import { Drawer, DrawerContent } from "./Drawer";
import { LoadingState } from "./Skeleton";

const announcerRegion = () => document.querySelector<HTMLElement>("[data-alias-announcer]");

/** Longer than the announcer's clear-then-set delay. */
const settle = () =>
  act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 120));
  });

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe("R2-1 — a LoadingState only clears its own announcement", () => {
  function Two({ showFirst }: { readonly showFirst: boolean }) {
    return (
      <AnnouncerProvider>
        {showFirst ? <LoadingState label="Chargement des comptes…" /> : null}
        <LoadingState label="Chargement des contacts…" />
      </AnnouncerProvider>
    );
  }

  it("keeps the other LoadingState's message when one unmounts", async () => {
    const { rerender } = renderWithI18n(<Two showFirst />);
    await waitFor(() => {
      expect(announcerRegion()?.textContent).toBe("Chargement des contacts…");
    });
    rerender(<Two showFirst={false} />);
    await settle();
    expect(announcerRegion()?.textContent).toBe("Chargement des contacts…");
  });

  it("clears the message when its owner unmounts", async () => {
    const { rerender } = renderWithI18n(
      <AnnouncerProvider>
        <LoadingState label="Chargement des contacts…" />
      </AnnouncerProvider>,
    );
    await waitFor(() => {
      expect(announcerRegion()?.textContent).toBe("Chargement des contacts…");
    });
    rerender(
      <AnnouncerProvider>
        <p>Contenu</p>
      </AnnouncerProvider>,
    );
    await settle();
    expect(announcerRegion()?.textContent).toBe("");
  });
});

describe("N1 — the announcer stays outside aria-hidden subtrees", () => {
  it("is rendered in document.body and announces a LoadingState inside an open Drawer", async () => {
    const { container } = renderWithI18n(
      <AnnouncerProvider>
        <main>Contenu</main>
        <Drawer open>
          <DrawerContent title="Filtres">
            <LoadingState label="Chargement des filtres…" />
          </DrawerContent>
        </Drawer>
      </AnnouncerProvider>,
    );
    // The modal hides the rest of the page from assistive technology…
    await waitFor(() => {
      expect(container.closest("[aria-hidden=true]")).not.toBeNull();
    });
    const region = announcerRegion();
    // …but not the announcer, which is a direct child of <body>, outside the app root.
    expect(region?.parentElement).toBe(document.body);
    expect(container.contains(region)).toBe(false);
    expect(region?.closest("[aria-hidden=true]")).toBeNull();
    await waitFor(() => {
      expect(region?.textContent).toBe("Chargement des filtres…");
    });
  });

  it("removes the region with the provider", () => {
    const { unmount } = renderWithI18n(
      <AnnouncerProvider>
        <p>Contenu</p>
      </AnnouncerProvider>,
    );
    expect(announcerRegion()).not.toBeNull();
    unmount();
    expect(announcerRegion()).toBeNull();
  });
});
