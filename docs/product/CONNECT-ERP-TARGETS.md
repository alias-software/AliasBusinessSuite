# Alias Connect — ERP targets (from D-05, 2026-11-25)

Status: **partially open** — exact patch versions, API/SDK licensing entitlement and sandbox access to be confirmed before real connector development (January 2027). Does not block M1 (mock adapter).

| ERP | Target | Interfaces (read-only) | Confirmed | To confirm |
|---|---|---|---|---|
| Sage X3 | V12 | SOAP web services, REST where available, read-only SQL Server | SOAP connectivity already tested by the owner | exact patch level; API licensing entitlement; sandbox |
| Sage 100 | Comptabilité + Gestion Commerciale | Objets Métiers SDK, read-only SQL Server | product scope | exact versions; SDK licensing; sandbox |
| Sage Intacct | later milestone | API | — | sandbox account and API access; must not delay X3/100 |

Rules (owner + ADR-0007):
- Sandboxes only; the owner arranges access and provides configuration when needed. **Never request or use production credentials.**
- No direct writes to ERP business tables; no write capability without an approved ADR.
- Connect stays ERP-independent: configurable connection profiles; version-specific adapters where needed.
- Field mappings come from official documentation, sandbox inspection and owner validation — never guessed.
- SQL access uses a dedicated read-only database login, least privilege, on views/tables explicitly approved.

Questions to settle before January: X3 V12 patch level and whether REST is available on the target installation; Objets Métiers SDK version and redistribution terms; SQL Server versions; network path from the ALIAS host to the sandboxes (VPN/Tailscale) and allow-listed endpoints.
