# ADR-0010: Licensing entitlements (design only — implementation M2)

- Status: Proposed
- Date: 2026-11-25

## Context
COMMERCIAL.md: signed entitlements per product/module, deployment/customer scope, expiry, optional offline activation; public-key verification; revocation/renewal; graceful expiry preserving data access/export; no destructive enforcement; signing keys offline or managed securely.

## Decision (proposed)
- Entitlement = JSON document (licence id, tenant id, customer name, product, edition, modules[] (including the optional `mcp` module per product, ADR-0012 — absent means MCP endpoints are not served), limits e.g. named users, deployment type cloud/on-prem, deployment fingerprint optional, issued/notBefore/expires, maintenance-until, key id) + detached signature.
- Signature: ECDSA P-256 / SHA-256 via .NET built-in cryptography (no custom crypto). Public keys (with key id for rotation) are embedded in product builds; private keys never in the repo, CI or shipped artefacts — held offline/HSM; signing tool in `tools/` builds only on the licensing workstation.
- Verification on startup and daily; result cached. States: valid → grace (expired < 30 days: full use + banner) → restricted (read-only + export; never data deletion or lock-out from export).
- Offline activation: entitlement file import by tenant admin. Revocation: online check for cloud; for offline on-prem, short-lived renewals as policy.

## Verification (M2)
Tests: valid, tampered, wrong key id, expired/grace/restricted transitions, module flag gating, clock skew; security review.

## Open questions
Edition contents and limits (pricing deferred); renewal period for offline sites.
