# M1 · T10: proposed wording for pre-production gates

- Date: 2026-12-29
- Status: **proposal only**. The register in [REVIEW-GATES.md](../../REVIEW-GATES.md) §7 belongs to the product owner. Nothing there was changed.
- To decide: add, change or reject each row. PP-16 and PP-17 record approvals already given; only their wording is new.

| ID | Proposed gate | Source | Proposed target |
|---|---|---|---|
| PP-16 | **Signed release artefacts:** every release artefact delivered to a customer (installers, packages, container images, CLI binaries, plugins) is signed; signatures are verified before installation or load; signing keys are kept outside the repository and CI logs, with restricted access and a documented rotation and revocation procedure; verified by automated tests. A released container image is scanned by digest, and that same digest is signed and published. Separate from PP-14. Buying a certificate or service needs owner approval | D-28 (approved, not yet written); ADR-0013 O-5 | before the first customer release |
| PP-17 | **No mock adapter in production artefacts:** no mock adapter assembly is present in any production build output or image; checked automatically on the artefact itself. The runtime refusal outside Development, Test and Demo stays | ADR-0014, D-30 (approved, not yet written) | before production deployment |
| PP-21 | **Hosting hardening:** forwarded headers accepted from known proxies only; HSTS; request size, rate and timeout limits at the proxy; the sign-in limit counts IPv6 by /64; throttled sign-ins and lockouts are audited; the D-36 residual risks are reviewed and each closed or accepted again; TLS to PostgreSQL required and certificate verified, and the host refuses a remote database without it | D-07 backlog, D-36, SEC-G2-3 | before any internet-facing or customer deployment |
| PP-22 | **First real ERP adapter:** allow-list of hosts a credential may be sent to (SEC-7); redaction covers JSON-escaped, percent-encoded, form and Base64 variants (SEC-12, R3-I1); sync rate limit and per-user limit across companies (SEC-4, SEC-9); length limit per value in `SyncRunner.RecordProblem`; the ERP's codes checked for variants that differ only by case; endpoint URLs validated against redirects and private or metadata addresses (SSRF); growth of dead letters capped | T06a and T06b reviews (R3-L1 for dead letters), ADR-0007, D-40 | before the first real adapter runs against a customer ERP |

Numbers 18 to 20 are already used. 16 and 17 were left free for these two approved gates.
