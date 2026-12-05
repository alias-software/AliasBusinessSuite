# Médina mockups (direction B, owner choice D-26)

Reference mockups of the visual direction **B — Médina**, chosen by the product owner in the Control Room (D-26, answered 2026-11-30). They are the visual source for the T07a restyle; on any conflict with the token notes of the art-direction agent, these files win, except where WCAG 2.2 AA requires otherwise (see [TOKENS.md](../TOKENS.md), "Deviations from the mockups").

| File | View | Origin |
|---|---|---|
| `B-desktop.html` | Customer accounts list + account drawer, French, 1440 × 900 | art-direction agent canvas `B-desktop.dc.html` (SHA-256 `e6a66f7a…e1d98c`) |
| `B-mobile-ar.html` | Customer accounts list, Arabic RTL, 390 × 844 | art-direction agent canvas `B-mobile-ar.dc.html` (SHA-256 `5127b753…df1bc0`) |

Copied 2026-12-05 from the art-direction session's temporary canvas folder. Two kinds of lines were removed from each file, nothing else was changed:

- `<script src="./support.js">` — the design-canvas runtime (not part of the repository);
- `<link rel="preconnect" href="https://fonts.googleapis.com">` and the Google Fonts stylesheet link (Inter, IBM Plex Sans Arabic) — no external CDN (CSP, on-premises). The product self-hosts the same two fonts (`web/packages/ui/fonts/`).

The files contain no other script, link or external URL. The `<script type="text/x-dc">` block is inert data for the canvas tool (the browser does not execute that type); it holds the synthetic sample rows. Without the canvas runtime the `{{…}}` placeholders are not filled, so open the files as source references, or compare with the screenshots of the implemented screens.

All names, ICE numbers and amounts in the mockups are synthetic.
