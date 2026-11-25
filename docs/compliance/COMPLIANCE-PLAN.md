# Compliance documentation plan (D-12)

- Review window: Q1 2027, **target completion 31 January 2027**.
- Final validation: a qualified Moroccan legal professional (to be appointed by the product owner).
- Claude Code prepares the technical documentation below; it is engineering input, **not legal advice**.
- Gate: legal compliance (PP-08) is mandatory before processing real customer data or any commercial deployment. M1 uses synthetic data only.

## Deliverables (prepared in docs/compliance/)
| # | Document | Content | Target |
|---|---|---|---|
| C1 | Data inventory and flows | personal data categories per product (CRM first), sources (manual, ERP), storage, processors | Dec 2026 |
| C2 | Controller / processor roles | ALIAS as processor for cloud customers; as controller for its own customer data; on-prem responsibilities | Jan 2027 |
| C3 | Law 09-08 / CNDP obligations | declarations/authorisations, purpose, proportionality, security measures, breach handling | Jan 2027 |
| C4 | Data-subject rights | access, export, rectification, opposition, deletion/anonymisation — product features and procedures (incl. audit `changes`) | Jan 2027 |
| C5 | Retention policy | per data category incl. audit and backups (feeds PP-06) | Jan 2027 |
| C6 | Cross-border transfers & hosting | Morocco vs EU options, sub-processors (feeds D-07) | Jan 2027 |
| C7 | DPA template | customer data processing agreement draft for lawyer review | Jan 2027 |
| C8 | Third-party licences | licence inventory incl. transitive dependencies, redistribution rights, required notices | continuous |
| C9 | SBOM | CycloneDX SBOM per product build (generated in CI, e.g. Trivy `--format cyclonedx`) | from first CI build |
| C10 | Attribution | THIRD-PARTY-NOTICES generated per release | per release |

DEPENDENCIES.md is maintained continuously (direct dependencies by hand; transitive via the generated SBOM). Paid or restrictive dependencies require owner approval.
